import { SvelteMap } from 'svelte/reactivity';
import type { ApiClient } from '../api/client';
import { isAbort, serverError, toApiError, type ApiError } from '../api/problem';
import type { AgentUiState, ClientState, ResumeEntry, ThreadMessage, UploadInfo } from '../api/types';
import { list, t } from '../i18n/t';
import { announcer } from '../shell/announcer.svelte';
import type { StateStore } from '../state/store.svelte';
import type { AgentEvent, AgentTransport, OutgoingMessage } from '../transport/AgentTransport';
import { draftOf, keepDraft, tabStorage, type Draft } from './drafts';
import type { ToolCall } from './toolSummaries';

export type ChatItem =
  | { kind: 'user'; id: string; text: string; uploads: string[] }
  | { kind: 'text'; id: string; text: string }
  | { kind: 'tool'; id: string; call: ToolCall }
  | { kind: 'answer'; id: string; title: string; answer: string }
  | { kind: 'failure'; id: string; error: ApiError };

/** A stored message as what the chat shows. */
export function toItems(messages: readonly ThreadMessage[]): ChatItem[] {
  const items: ChatItem[] = [];
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- It lives only as long as this call.
  const calls = new Map<string, ToolCall>();
  for (const message of messages) {
    if (message.isDetached === true) continue;
    switch (message.role) {
      case 'user':
        items.push({ kind: 'user', id: message.id, text: message.text, uploads: message.uploads });
        break;
      case 'assistant':
        if (message.text.trim() !== '') items.push({ kind: 'text', id: message.id, text: message.text });
        for (const { id, name, arguments: args } of message.toolCalls) {
          const call: ToolCall = { id, name, args, result: null, isError: false };
          calls.set(id, call);
          items.push({ kind: 'tool', id, call });
        }
        break;
      case 'tool': {
        const call = calls.get(message.toolCallId);
        if (call !== undefined) {
          call.result = message.result;
          call.isError = message.isError === true;
        }
        break;
      }
      case 'interaction':
        items.push({ kind: 'answer', id: message.id, title: message.title, answer: answerInWords(message, calls.get(message.toolCallId ?? '')?.args) });
        break;
    }
  }
  return items;
}

/** What the server has of a conversation, as the app names it with the next request. */
export function toHistory(messages: readonly ThreadMessage[]): OutgoingMessage[] {
  return messages.flatMap((message): OutgoingMessage[] => {
    if (message.isDetached === true) return [];
    switch (message.role) {
      case 'user':
        return [{ id: message.id, role: 'user', text: message.text, uploads: message.uploads }];
      case 'assistant':
        return [{ id: message.id, role: 'assistant' }];
      case 'tool':
        return [{ id: message.id, role: 'tool', toolCallId: message.toolCallId }];
      case 'interaction':
        return [];
    }
  });
}

/** What a button said. The answer has only the ID of the option, and the call that asked has its words. */
function labelOf(choice: string, args: string | undefined): string {
  try {
    const { options } = JSON.parse(args ?? '{}') as { options?: { id?: unknown; label?: unknown }[] };
    const label = Array.isArray(options) ? options.find((option) => option.id === choice)?.label : undefined;
    return typeof label === 'string' ? label : choice;
  } catch {
    return choice;
  }
}

function answerInWords(message: ThreadMessage & { role: 'interaction' }, args: string | undefined): string {
  if (message.isExpired === true) return t('answer.expired');
  if (message.status === 'cancelled') return t('answer.cancelled');
  let response: Record<string, unknown> = {};
  try {
    response = JSON.parse(message.response ?? '{}') as Record<string, unknown>;
  } catch {
    // Shown as an answer without details.
  }
  const comment = typeof response['comment'] === 'string' && response['comment'] !== '' ? ` ${t('answer.comment', { comment: response['comment'] })}` : '';
  switch (message.kind) {
    case 'approval':
    case 'outlineReview': {
      const isEdited = typeof response['editedArgs'] === 'object' && response['editedArgs'] !== null;
      return (response['approved'] === true ? (isEdited ? t('answer.approvedEdited') : t('answer.approved')) : t('answer.declined')) + comment;
    }
    case 'choice':
      return t('answer.choice', { choice: labelOf(String(response['choice'] ?? ''), args) });
    case 'input':
      return list(
        Object.values(response).map((value) => (value === true ? t('answer.yes') : value === false ? t('answer.no') : String(value))),
      );
    default:
      // A kind that a later server has.
      return t('answer.given') + comment;
  }
}

/** A text that comes back, and what was begun after it. */
const together = (text: string, later: string): string => (later.trim() === '' ? text : `${text}\n${later}`);

/** How long a stop waits for the run that it is for, before it ends the request. */
const STOP_WAIT_MS = 3000;

/** One conversation with the agent (FR-AGT-404). The server keeps it; this shows it and adds what streams in until the server has the whole of it. */
export class ChatSession {
  items = $state<ChatItem[]>([]);
  isLoaded = $state(false);
  isStreaming = $state(false);
  isStopping = $state(false);
  private written = $state('');
  private attached = $state.raw<UploadInfo[]>([]);
  thread = $state.raw<string | null>(null);
  /** The names of the files that go with messages, by their IDs. */
  readonly names = new SvelteMap<string, string>();
  /** What the open questions say as plain text, by their IDs. */
  readonly questionTexts = new SvelteMap<string, string>();

  private history: OutgoingMessage[] = [];
  /** What was sent and is not with the server yet. */
  private leaving: Draft | null = null;
  /** Whether the server may have messages that are not in `history`. */
  private isBehind = false;
  private request: AbortController | null = null;
  /** The run that the state had when the request began. */
  private runBefore: string | null = null;
  /** Set while a stop waits for the run that it is for. */
  private stopWait: ReturnType<typeof setTimeout> | null = null;

  constructor(
    private readonly workspace: string,
    private readonly api: Pick<ApiClient, 'threads' | 'thread' | 'createThread' | 'cancelRun' | 'deleteUpload'>,
    private readonly store: Pick<StateStore, 'current' | 'snapshot' | 'patch' | 'reload'>,
    private readonly transport: () => Promise<AgentTransport>,
    private readonly client: () => ClientState,
    private readonly newId: () => string = () => crypto.randomUUID(),
    private readonly storage = tabStorage(),
  ) {
    const { text, attachments } = draftOf(workspace, storage);
    this.written = text;
    this.attached = [...attachments];
    for (const file of attachments) this.names.set(file.id, file.name);
  }

  /** The text that is being written. The tab keeps it until it is sent. */
  get draft(): string {
    return this.written;
  }

  set draft(text: string) {
    this.written = text;
    this.keep();
  }

  /** The files that go with it. */
  get attachments(): UploadInfo[] {
    return this.attached;
  }

  set attachments(files: UploadInfo[]) {
    this.attached = files;
    this.keep();
  }

  private keep(): void {
    const { leaving, written, attached } = this;
    keepDraft(this.workspace, { text: leaving === null ? written : together(leaving.text, written), attachments: [...(leaving?.attachments ?? []), ...attached] }, this.storage);
  }

  /** Opens the conversation that a run belongs to, or the last one. */
  async open(): Promise<void> {
    const run = this.store.current?.run ?? null;
    const isActive = run !== null && (run.state === 'running' || run.state === 'waiting');
    if (isActive) this.thread = run.threadId;
    if (this.thread === null) {
      const threads = await this.api.threads(this.workspace);
      // A message that was sent meanwhile has a conversation already.
      this.thread ??= threads.toSorted((a, b) => Date.parse(b.updatedAt) - Date.parse(a.updatedAt))[0]?.id ?? null;
    }
    await this.reload();
  }

  /** Takes the conversation as the server has it. */
  async reload(): Promise<void> {
    const { thread } = this;
    if (thread !== null) {
      const { messages, files } = await this.api.thread(this.workspace, thread);
      // Another conversation or a new message came first.
      if (this.thread !== thread || this.isStreaming) return;
      for (const file of files) this.names.set(file.id, file.name);
      const failures = this.items.filter((item) => item.kind === 'failure');
      this.history = toHistory(messages);
      this.items = [...toItems(messages), ...(failures.length > 0 ? failures : this.failureOfRun())];
    }
    this.isBehind = false;
    this.isLoaded = true;
  }

  /** Why the last run of this conversation failed, for a page that was not there when it did. */
  private failureOfRun(): ChatItem[] {
    const run = this.store.current?.run ?? null;
    if (run === null || run.threadId !== this.thread || run.state !== 'failed' || run.failure === undefined) return [];
    const { code, message, hint = null } = run.failure;
    return [{ kind: 'failure', id: run.id, error: serverError(message, { code, hint }) }];
  }

  /** Starts another conversation with the next message. */
  startNew(): void {
    this.thread = null;
    this.history = [];
    this.items = [];
    this.isBehind = false;
  }

  /** Sends what was written. When the server refuses it, the text comes back into the field and the failure is shown. */
  async send(): Promise<void> {
    const text = this.draft.trim();
    if (this.isStreaming || (text === '' && this.attachments.length === 0)) return;
    const { attachments } = this;
    this.leaving = { text, attachments };
    this.draft = '';
    this.attachments = [];
    const isTaken = await this.post(text, attachments.map((file) => file.id));
    this.arrived();
    if (isTaken) return;
    // What the person began meanwhile comes after it.
    this.draft = together(text, this.draft);
    this.attachments = [...attachments, ...this.attachments];
  }

  /** Takes a file out of the message. The server forgets it too, because a deck has room for a few files only. */
  detach(file: UploadInfo): void {
    this.attachments = this.attachments.filter((item) => item !== file);
    this.api.deleteUpload(this.workspace, file.id).catch(() => {
      // It takes the place of another file until the deck is deleted, and nobody waits for it.
    });
  }

  /** The server has what was sent, so the tab forgets it. */
  private arrived(): void {
    if (this.leaving === null) return;
    this.leaving = null;
    this.keep();
  }

  /** Sends a request that the app wrote for the person, and leaves alone what the person is writing. Returns whether the server took it. */
  async ask(text: string, uploads: readonly UploadInfo[] = []): Promise<boolean> {
    return !this.isStreaming && (await this.post(text, uploads.map((file) => file.id)));
  }

  private async post(text: string, uploads: string[]): Promise<boolean> {
    const message: OutgoingMessage = { id: this.newId(), role: 'user', text, uploads };
    this.items = [...this.items.filter((item) => item.kind !== 'failure'), { kind: 'user', id: message.id, text, uploads }];
    const isTaken = await this.run(message);
    if (!isTaken) this.items = this.items.filter((item) => item.id !== message.id);
    return isTaken;
  }

  /** Answers the open questions of the waiting run, all at once. */
  async resume(answers: ResumeEntry[]): Promise<boolean> {
    if (this.isStreaming) return false;
    this.items = this.items.filter((item) => item.kind !== 'failure');
    const run = this.store.current?.run;
    if (run?.state === 'waiting') this.thread = run.threadId;
    return this.run(null, answers);
  }

  async stop(): Promise<void> {
    const run = this.store.current?.run ?? null;
    this.isStopping = true;
    // The run of the message that was just sent is not known yet: it is stopped as soon as it is, and without an answer the request ends.
    if (this.isStreaming && !this.isRunKnown()) {
      this.stopWait ??= setTimeout(() => this.request?.abort(), STOP_WAIT_MS);
      return;
    }
    try {
      if (run === null) this.request?.abort();
      else await this.api.cancelRun(run.id);
    } catch (error) {
      // The server ends a run whose reader is gone.
      this.request?.abort();
      if (toApiError(error).status !== 404) throw error;
    } finally {
      if (!this.isStreaming) this.isStopping = false;
    }
  }

  /** Runs one segment, and returns whether the server took it. */
  private async run(message: OutgoingMessage | null, resume?: ResumeEntry[]): Promise<boolean> {
    const request = new AbortController();
    this.request = request;
    this.isStreaming = true;
    this.runBefore = this.store.current?.run?.id ?? null;
    let isTaken = false;
    try {
      if (this.isBehind && this.thread !== null) this.history = toHistory((await this.api.thread(this.workspace, this.thread)).messages);
      this.thread ??= (await this.api.createThread(this.workspace)).id;
      const transport = await this.transport();
      await transport.run(
        {
          workspaceId: this.workspace,
          threadId: this.thread,
          runId: this.newId(),
          messages: message === null ? this.history : [...this.history, message],
          client: this.client(),
          ...(resume === undefined ? {} : { resume }),
        },
        (event) => {
          if (event.type !== 'failed') {
            isTaken = true;
            this.arrived();
          }
          this.take(event);
          this.stopWhenKnown();
        },
        request.signal,
      );
    } catch (error) {
      if (!isAbort(error)) this.fail(toApiError(error));
    } finally {
      this.endStopWait();
      this.isStreaming = false;
      this.isStopping = false;
      this.request = null;
    }
    // The IDs that the server gave to the messages are needed for the next request.
    this.isBehind = true;
    if (isTaken) {
      await this.reload().catch(() => {
        // The next request loads it first, and what is on the page is right.
      });
    }
    return isTaken;
  }

  /** Whether the state has the run of this request, and not the one before it. A run that goes on after an answer keeps its ID. */
  private isRunKnown(): boolean {
    const run = this.store.current?.run ?? null;
    return run !== null && (run.id !== this.runBefore || run.state === 'running');
  }

  private stopWhenKnown(): void {
    if (this.stopWait === null || !this.isRunKnown()) return;
    this.endStopWait();
    this.stop().catch((error: unknown) => this.fail(toApiError(error)));
  }

  private endStopWait(): void {
    if (this.stopWait !== null) clearTimeout(this.stopWait);
    this.stopWait = null;
  }

  private fail(error: ApiError): void {
    this.items.push({ kind: 'failure', id: this.newId(), error });
  }

  private take(event: AgentEvent): void {
    switch (event.type) {
      case 'started':
        announcer.say(t('say.working'));
        break;
      case 'textStarted':
        this.items.push({ kind: 'text', id: event.messageId, text: '' });
        break;
      case 'text': {
        const item = this.items.findLast((candidate) => candidate.kind === 'text' && candidate.id === event.messageId);
        if (item?.kind === 'text') item.text += event.delta;
        else this.items.push({ kind: 'text', id: event.messageId, text: event.delta });
        // The marks of Markdown are no words.
        announcer.stream(event.delta.replace(/[*_`#|]+/g, ''));
        break;
      }
      case 'textEnded':
        announcer.stream('\n');
        break;
      case 'toolStarted':
        this.items.push({ kind: 'tool', id: event.toolCallId, call: { id: event.toolCallId, name: event.name, args: '', result: null, isError: false } });
        break;
      case 'toolArguments': {
        const call = this.call(event.toolCallId);
        if (call !== null) call.args += event.delta;
        break;
      }
      case 'toolResult': {
        const call = this.call(event.toolCallId);
        if (call !== null) {
          call.result = event.content;
          call.isError = event.isError;
        }
        break;
      }
      case 'state':
        this.store.snapshot(event.state);
        break;
      case 'patch':
        this.store.patch(event.patch);
        break;
      case 'questionText':
        this.questionTexts.set(event.interactionId, event.text);
        break;
      case 'finished':
        announcer.say(t(({ success: 'say.done', interrupt: 'say.waiting', cancelled: 'say.stopped' } as const)[event.outcome]));
        break;
      case 'failed':
        this.fail(serverError(event.message, { code: event.code, hint: event.hint }));
        break;
    }
  }

  private call(id: string): ToolCall | null {
    const item = this.items.findLast((candidate) => candidate.kind === 'tool' && candidate.id === id);
    return item?.kind === 'tool' ? item.call : null;
  }
}

/** Whether the agent works on the deck now, from this page or from another place. */
export const isRunning = (state: AgentUiState | null): boolean => state?.run?.state === 'running';
