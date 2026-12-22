import { afterEach, describe, expect, it, vi } from 'vitest';
import { listAudit, type AuditEntryDto } from '../../api/audit';
import { jsonResponse, mockFetch } from '../../api/testing';
import { issueHistoryLine } from '../issues/issueHistoryLines';
import { listSearchSchemaFor, toListState } from '../list/listSearch';
import { auditFilters } from './auditFilters';
import { auditActionLabel, auditSummary, auditWho } from './auditLabels';

afterEach(() => vi.unstubAllGlobals());

const entry = (overrides: Partial<AuditEntryDto>): AuditEntryDto => ({
  id: 'a1',
  eventId: 'e1',
  tenantId: 't1',
  userId: 'u1234567890',
  userName: 'Erin',
  occurredAt: '2026-12-22T15:42:00Z',
  correlationId: 'c1',
  recordType: 'Issue',
  recordId: 'i1',
  recordLabel: 'WEB-12',
  action: 'updated',
  description: null,
  values: [],
  ...overrides,
});

const change = (field: string, oldValue: unknown, newValue: unknown) => ({ field, oldValue, newValue });

describe('issue History lines (GU-39)', () => {
  it('names the field and its values in words', () => {
    expect(issueHistoryLine(entry({ values: [change('priority', 1, 4)] }))).toEqual({ who: 'Erin', text: 'changed Priority from High to Lowest' });
    expect(issueHistoryLine(entry({ values: [change('status', 0, 2), change('type', 0, 1)] }))?.text).toBe(
      'changed Status from To Do to Done and Type from Task to Bug',
    );
  });

  it('shows the assignee by name, hides the ids, and shortens the description and the flag', () => {
    const line = issueHistoryLine(
      entry({
        values: [
          change('assigneeId', null, 'u2'),
          change('assigneeName', null, 'Dana'),
          change('description', 'a long text', 'a longer text'),
          change('isFlagged', false, true),
        ],
      }),
    );
    expect(line?.text).toBe('changed Assignee from Unassigned to Dana and the description and flagged the issue');
    expect(issueHistoryLine(entry({ values: [change('isFlagged', true, false)] }))?.text).toBe('removed the flag');
  });

  it('says created and deleted, and nothing for a change it does not show', () => {
    expect(issueHistoryLine(entry({ action: 'created', userName: 'Dana', values: {} }))).toEqual({ who: 'Dana', text: 'created the issue' });
    expect(issueHistoryLine(entry({ action: 'deleted', values: null }))?.text).toBe('deleted the issue');
    expect(issueHistoryLine(entry({ values: [change('reporterName', 'a', 'b')] }))).toBeNull();
  });

  it('names someone without a name by their id, and no one as the system', () => {
    expect(auditWho({ userName: null, userId: 'u1234567890' })).toBe('user u1234567');
    expect(auditWho({ userName: null, userId: null })).toBe('System');
  });
});

describe('the Audit log (GU-39)', () => {
  it('words its actions and details', () => {
    expect(auditActionLabel('updated')).toBe('Updated');
    expect(auditActionLabel('project.key-changed')).toBe('project.key-changed');
    expect(auditSummary(entry({ values: [change('priority', 1, 4), change('title', 'a', 'b')] }))).toBe('changed priority, title');
    expect(auditSummary(entry({ action: 'project.key-changed', description: 'changed the project key from WS to WEB', values: {} }))).toBe(
      'changed the project key from WS to WEB',
    );
  });

  it('keeps its filters in the address and sends them as FilterParams', async () => {
    const state = toListState(listSearchSchemaFor(auditFilters).parse({ who: 'erin', action: 'key' }), auditFilters);
    const mock = mockFetch({
      '/api/audit?pageNumber=1&pageSize=25&containsFilters%5BuserName%5D=erin&containsFilters%5Baction%5D=key': [
        () => jsonResponse(200, { data: { items: [], pageNumber: 1, pageSize: 25, totalRecords: 0, totalPages: 0 }, success: true, message: 'Success', statusCode: 200 }),
      ],
    });

    await listAudit(state);

    expect(mock).toHaveBeenCalledOnce();
  });
});