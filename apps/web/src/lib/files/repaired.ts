import { ApiError } from '../api/problem';
import { t } from '../i18n/t';

// A damaged deck still opens, with what the server could read of it. The person has to know, because slides can be missing and only the person can find a better copy.

/** What a person is told about a file that was damaged. */
export const damaged = (): ApiError => new ApiError(t('repaired.why'), { code: 'REPAIRED', hint: t('repaired.hint') });

const made = new Set<string>();

/** Notes that a deck was made of a damaged file, for the page of the deck, which opens next. It is kept in memory only. */
export const noteRepaired = (workspace: string): void => void made.add(workspace);

/** Whether a deck was just made of a damaged file. It says so once. */
export const wasRepaired = (workspace: string): boolean => made.delete(workspace);
