import { t } from '../i18n/t';
import type { Problem } from './types';

/** A failure that a person can be shown: what happened, the code of the server and what to do (FR-AGT-415). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly hint: string | null;
  readonly retryAfter: number | null;

  constructor(message: string, options: { status?: number; code?: string; hint?: string | null; retryAfter?: number | null } = {}) {
    super(message);
    this.name = 'ApiError';
    this.status = options.status ?? 0;
    this.code = options.code ?? (this.status === 0 ? 'NETWORK' : `HTTP ${this.status}`);
    this.hint = options.hint ?? null;
    this.retryAfter = options.retryAfter ?? null;
  }
}

/**
 * What the app says to a person for a code of the server. The server speaks to programs too, and calls a deck a workspace and a person a principal. A code that is not here
 * is shown in the words of the server, which name what is special about the failure.
 */
const WORDS: Partial<Record<string, { message?: () => string; hint: (given: string | null) => string | null }>> = {
  PSA4101: { message: () => t('error.gone'), hint: () => t('error.goneHint') },
  PSA4102: { message: () => t('error.busy'), hint: () => t('error.busyHint') },
  PSA4103: { message: () => t('error.asked'), hint: () => t('error.askedHint') },
  PSA4104: { message: () => t('error.answered'), hint: () => t('error.answeredHint') },
  PSA4105: { message: () => t('answer.expired'), hint: () => t('error.expiredHint') },
  PSA4109: { message: () => t('error.model'), hint: () => t('error.modelHint') },
  // The hint of the code tells whoever writes requests to look at the pointer. A hint for this one failure stays.
  PSA4110: { hint: (given) => (given !== null && /\bpointer\b/.test(given) ? null : given) },
  PSA4114: { hint: () => t('error.storeHint') },
};

/** A failure that the server named, in the words of the app. */
export function serverError(message: string, options: ConstructorParameters<typeof ApiError>[1] & { code: string }): ApiError {
  const words = WORDS[options.code];
  return new ApiError(words?.message?.() ?? message, words === undefined ? options : { ...options, hint: words.hint(options.hint ?? null) });
}

const text = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null);

/** The first message of the error array of rejected operations or of an export, which says more than the title of the status. */
function firstError(errors: unknown): string | null {
  const first: unknown = Array.isArray(errors) ? errors[0] : null;
  return typeof first === 'object' && first !== null ? text((first as { message?: unknown }).message) : null;
}

/** Reads a problem document (RFC 9457). An answer that is none, such as one of a proxy, gives its status. */
export async function readProblem(response: Response): Promise<ApiError> {
  const seconds = Number(response.headers.get('Retry-After') ?? Number.NaN);
  const options = { status: response.status, retryAfter: Number.isFinite(seconds) && seconds >= 0 ? seconds : null };
  try {
    const problem = (await response.json()) as Partial<Problem> | null;
    if (typeof problem === 'object' && problem !== null) {
      const message = firstError(problem.errors) ?? text(problem.detail) ?? text(problem.title);
      if (message !== null) {
        const code = text(problem.code);
        const hint = text(problem.hint);
        return code === null ? new ApiError(message, { ...options, hint }) : serverError(message, { ...options, code, hint });
      }
    }
  } catch {
    // Not JSON.
  }
  return new ApiError(t('error.refused'), options);
}

/** Any thrown value as something to show. */
export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) return error;
  if (error instanceof TypeError) {
    return new ApiError(t('error.unreachable'), { hint: t('error.unreachableHint') });
  }
  return new ApiError(error instanceof Error && error.message !== '' ? error.message : t('error.app'), { code: 'APP' });
}

export function isAbort(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError';
}
