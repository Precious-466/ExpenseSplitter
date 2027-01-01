import { isAxiosError } from 'axios';

/** Turns any failed request into a message that tells the user what went wrong. */
export function getErrorMessage(error: unknown, fallback: string): string {
  if (!isAxiosError(error)) return fallback;
  if (!error.response) return "Can't reach the server. Check your connection and that the backend is running, then try again.";

  const { data, status } = error.response;
  // The API sends its own messages as plain text. Objects are framework errors, which React can't display.
  if (typeof data === 'string' && data && status < 500) return data;
  if (status === 403) return "You don't have access to this.";
  if (status === 404) return 'This no longer exists. It may have been deleted.';
  if (status >= 500) return 'Something went wrong on the server. Please try again.';
  return fallback;
}
