import Box from '@mui/material/Box';
import { Flag } from 'lucide-react';
import Typography from '@mui/material/Typography';
import type { IssueDto } from '../../api/issues';
import type { ListColumn } from '../list/ListTable';
import { issuePriorityLabel, issueStatusLabel, issueTypeLabel } from './issueLabels';
import { iconSize } from '../../theme/tokens';

/** A due date (`yyyy-mm-dd`, a day with no time) as a short local date, read as that day wherever the person is. */
function dueText(day: string): string {
  const [year, month, date] = day.split('-').map(Number) as [number, number, number];
  return new Date(year, month - 1, date).toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
}

/**
 * The issue lists' columns (GU-92D), by name, so a project's list and For you look the same. Each list picks the
 * ones it shows; a column's `filter` is the `param` of the list's column filter (`issueFilters`, `myIssueFilters`).
 */
export const issueColumns = {
  key: {
    label: 'Key',
    sortField: 'key',
    render: (issue) => (
      <Typography variant="body2" noWrap>
        {issue.key}
      </Typography>
    ),
  },
  project: { label: 'Project', sortField: 'projectName', filter: 'project', render: (issue) => issue.projectName },
  type: { label: 'Type', filter: 'type', render: (issue) => issueTypeLabel(issue.type) },
  title: { label: 'Title', sortField: 'title', filter: 'title', render: (issue) => issue.title },
  area: { label: 'Area', sortField: 'areaName', filter: 'area', render: (issue) => issue.areaName },
  status: { label: 'Status', sortField: 'status', filter: 'status', render: (issue) => issueStatusLabel(issue.status) },
  priority: { label: 'Priority', sortField: 'priority', filter: 'priority', render: (issue) => issuePriorityLabel(issue.priority) },
  assignee: {
    label: 'Assignee',
    sortField: 'assigneeName',
    filter: 'assignee',
    render: (issue) =>
      issue.assigneeName ?? (
        <Typography variant="body2" color="text.secondary" component="span">
          Unassigned
        </Typography>
      ),
  },
  due: { label: 'Due', sortField: 'dueDate', filter: 'due', render: (issue) => (issue.dueDate ? dueText(issue.dueDate) : null) },
  flagged: {
    label: 'Flagged',
    filter: 'flagged',
    render: (issue) => (issue.isFlagged ? <Box component="span" role="img" aria-label="Flagged" sx={{ display: 'inline-flex', color: 'error.main' }}><Flag size={iconSize.inline} /></Box> : null),
  },
  updated: {
    label: 'Updated',
    sortField: 'updatedAt',
    filter: 'updated',
    render: (issue) => new Date(issue.updatedAt ?? issue.createdAt).toLocaleDateString(),
  },
} satisfies Record<string, ListColumn<IssueDto>>;
