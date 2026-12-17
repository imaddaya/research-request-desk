import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, Draft, api, errorMessage, filterQuery, validateDraft } from './models';
const valid: Draft = {title: 'Evaluate sector trends', subject: 'Sector research', description: 'Compare the main demand drivers.', priority: 'High', ownerId: 1, dueDate: '2027-01-15'};
describe('request validation', () => {
  it('accepts an unassigned request and permits past dates', () => {
    expect(validateDraft({...valid, ownerId: null, dueDate: '2020-01-01'})).toBeNull();
  });
  it.each([
    [{title: '    '}, 'title'], [{title: 'a'.repeat(121)}, 'title'],
    [{subject: 'x'}, 'subject'], [{subject: 'a'.repeat(61)}, 'subject'],
    [{description: 'too short'}, 'details'], [{description: 'a'.repeat(2001)}, 'details'],
    [{dueDate: ''}, 'date'], [{dueDate: '2027-02-30'}, 'date'], [{dueDate: '2027-13-01'}, 'date'],
  ])('rejects invalid fields: %o', (changes, expected) => {
    expect(validateDraft({...valid, ...changes})).toContain(expected);
  });
});
describe('queue filters', () => {
  it('omits blanks and encodes a combined title or subject search', () => {
    const query = filterQuery({ search: '  rates & banks  ', status: 'In review', priority: '', ownerId: 'unassigned' });
    const params = new URLSearchParams(query);
    expect(Object.fromEntries(params)).toEqual({search: 'rates & banks', status: 'In review', ownerId: 'unassigned'});
  });
  it('keeps numeric owner filters and clears all filters', () => {
    expect(filterQuery({search: '', status: '', priority: '', ownerId: '2'})).toBe('ownerId=2');
    expect(filterQuery({search: '', status: '', priority: '', ownerId: ''})).toBe('');
  });
});
describe('API errors', () => {
  afterEach(() => vi.unstubAllGlobals());
  it('retains the actionable server message and conflict status', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({message: 'Version has changed.'}), {status: 409})));
    await expect(api('/requests/1', 'PUT', {...valid, version: 1})).rejects.toMatchObject({status: 409, message: 'Version has changed.'});
  });
  it('maps unavailable database and invalid JSON to useful errors', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('not json', {status: 503})));
    await expect(api('/requests')).rejects.toMatchObject({status: 503, message: errorMessage(503)});
  });
  it('maps network failures without leaking internals', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('internal address')));
    await expect(api('/requests')).rejects.toEqual(new ApiError(0, errorMessage(0)));
  });
  it('uses same-origin URLs and serializes the version sent by the caller', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response('{}', {status: 200}));
    vi.stubGlobal('fetch', fetchMock);
    await api('/requests/4/notes', 'POST', {version: 7, body: 'Research update'});
    expect(fetchMock).toHaveBeenCalledWith('/api/requests/4/notes', expect.objectContaining({method: 'POST', body: JSON.stringify({version: 7, body: 'Research update'})}));
  });
});
