export type Status = 'New' | 'In review' | 'Completed';
export type Priority = 'High' | 'Medium' | 'Low';
export interface Analyst { id: number; name: string; initials: string }
export interface Draft { title: string; subject: string; description: string; priority: Priority; ownerId: number | null; dueDate: string }
export interface ResearchRequest extends Draft { id: number; status: Status; ownerName: string; version: number; createdAt: string; updatedAt: string }
export interface Activity { id: number; kind: string; message: string; createdAt: string }
export interface Detail { request: ResearchRequest; activity: Activity[] }
export interface Queue { items: ResearchRequest[]; summary: { open: number; inReview: number; completed: number; overdue: number } }
export interface Filters { search: string; status: string; priority: string; ownerId: string }
export const blankDraft = (): Draft => ({ title: '', subject: '', description: '', priority: 'Medium', ownerId: null, dueDate: '' });
export function validateDraft(draft: Draft): string | null {
  if (draft.title.trim().length < 5 || draft.title.trim().length > 120) return 'Enter a title between 5 and 120 characters.';
  if (draft.subject.trim().length < 2 || draft.subject.trim().length > 60) return 'Enter a subject between 2 and 60 characters.';
  if (draft.description.trim().length < 10 || draft.description.trim().length > 2000) return 'Enter research details between 10 and 2,000 characters.';
  if (!['High', 'Medium', 'Low'].includes(draft.priority)) return 'Choose a valid priority.';
  if (!/^\d{4}-\d{2}-\d{2}$/.test(draft.dueDate) || Number.isNaN(Date.parse(draft.dueDate)) || new Date(draft.dueDate).toISOString().slice(0, 10) !== draft.dueDate) return 'Choose a valid due date.';
  return null;
}
export function filterQuery(filters: Filters): string {
  const params = new URLSearchParams();
  Object.entries(filters).forEach(([key, value]) => { if (value.trim()) params.set(key, value.trim()); });
  return params.toString();
}
export function errorMessage(status: number, message?: string): string {
  if (message) return message;
  if (status === 409) return 'This request has changed or the action is unavailable. Reload the latest record before continuing.';
  if (status === 503) return 'The database is unavailable. Please try again shortly.';
  if (status === 404) return 'This request could not be found. Refresh the queue.';
  if (status === 400) return 'Please check the request fields and try again.';
  return 'Could not connect to the request desk. Check your connection and try again.';
}
export class ApiError extends Error { constructor(public status: number, message: string) { super(message); } }
export async function api<T>(path: string, method = 'GET', body?: unknown): Promise<T> {
  let response: Response;
  try { response = await fetch('/api' + path, { method, headers: body === undefined ? {} : { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) }); }
  catch { throw new ApiError(0, errorMessage(0)); }
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new ApiError(response.status, errorMessage(response.status, data.message));
  return data as T;
}
