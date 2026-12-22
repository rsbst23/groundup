import Box from '@mui/material/Box';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { formatDateTime } from '../common/dates';
import { issueHistoryQueryOptions } from './issuesQuery';
import { issueHistoryLine } from './issueHistoryLines';

/**
 * The issue's History (GU-39), newest first: who did what and when, from the audit log. A change shows when its event
 * has been delivered (a second or two; longer while delivery is paused or a listener is being retried).
 */
export function IssueHistory({ issueKey }: { issueKey: string }) {
  const history = useQuery(issueHistoryQueryOptions(issueKey));
  const lines = (history.data?.items ?? [])
    .map((entry) => ({ entry, line: issueHistoryLine(entry) }))
    .filter((l) => l.line !== null)
    .reverse();
  return (
    <Box component="section" aria-label="History">
      <Typography variant="subtitle2" gutterBottom>
        History
      </Typography>
      {history.isError ? (
        <Typography variant="body2" color="text.secondary">
          The history could not be loaded.
        </Typography>
      ) : lines.length === 0 ? (
        <Typography variant="body2" color="text.secondary">
          {history.isPending ? 'Loading…' : 'Nothing yet: changes appear here a moment after they are saved.'}
        </Typography>
      ) : (
        <Stack component="ol" spacing={0.75} sx={{ m: 0, p: 0, listStyle: 'none' }}>
          {lines.map(({ entry, line }) => (
            <Typography component="li" variant="body2" key={entry.id}>
              <strong>{line!.who}</strong> {line!.text}
              <Typography component="span" variant="body2" color="text.secondary">
                {' · '}
                {formatDateTime(entry.occurredAt)}
              </Typography>
            </Typography>
          ))}
        </Stack>
      )}
    </Box>
  );
}