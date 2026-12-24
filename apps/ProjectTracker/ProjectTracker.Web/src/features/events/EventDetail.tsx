import { X } from 'lucide-react';
import Box from '@mui/material/Box';
import Chip from '@mui/material/Chip';
import IconButton from '@mui/material/IconButton';
import Stack from '@mui/material/Stack';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { DeliveryStatus, dismissDelivery, retryDelivery, type DeliveryDto } from '../../api/events';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PermissionButton } from '../access/PermissionButton';
import { PermissionKeys } from '../access/permissions';
import { formatDateTime } from '../common/dates';
import { deliveryStatusLabel, eventStatusLabel, eventTypeLabel, listenerLabel } from './eventLabels';
import { eventQueryOptions, eventsKey } from './eventsQuery';
import { iconSize } from '../../theme/tokens';

interface EventDetailProps {
  eventId: string;
  /** Who caused it, in words. */
  who: string;
  onClose: () => void;
}

const statusColor = (status: number) => (status === DeliveryStatus.Delivered ? 'success' : status === DeliveryStatus.Failed ? 'error' : 'default');

/**
 * One event (GU-125): what happened, its content as published, and each listener's delivery: its status, attempts and
 * last error, with Retry and Dismiss for a failed one (events.retry).
 */
export function EventDetail({ eventId, who, onClose }: EventDetailProps) {
  const queryClient = useQueryClient();
  const detail = useQuery(eventQueryOptions(eventId));
  const change = useMutation({
    mutationFn: ({ delivery, action }: { delivery: DeliveryDto; action: 'retry' | 'dismiss' }) =>
      action === 'retry' ? retryDelivery(eventId, delivery.id) : dismissDelivery(eventId, delivery.id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: eventsKey }),
  });

  if (detail.isError) {
    return <ErrorPanel error={detail.error} title="Could not load the event" />;
  }
  if (!detail.data) {
    return <Typography color="text.secondary">Loading…</Typography>;
  }
  const { event, content, deliveries } = detail.data;
  return (
    <Stack spacing={2}>
      <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'flex-start' }}>
        <Box>
          <Typography variant="h6" component="h3">
            {eventTypeLabel(event.type)} {event.recordLabel}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {formatDateTime(event.occurredAt)} by {who} · {eventStatusLabel(event.status)}
          </Typography>
        </Box>
        <Tooltip title="Close">
          <IconButton aria-label="Close the event" onClick={onClose}>
            <X size={iconSize.toolbar} />
          </IconButton>
        </Tooltip>
      </Stack>
      {change.isError && <ErrorPanel error={change.error} title="Could not change the delivery" />}
      <Box>
        <Typography variant="subtitle2" gutterBottom>
          Listeners
        </Typography>
        {deliveries.length === 0 ? (
          <Typography variant="body2" color="text.secondary">
            Nothing must receive this event: it is kept to be shown here.
          </Typography>
        ) : (
          <Table size="small" aria-label="Listeners">
            <TableHead>
              <TableRow>
                <TableCell>Listener</TableCell>
                <TableCell>Status</TableCell>
                <TableCell>Attempts</TableCell>
                <TableCell>Last error</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {deliveries.map((delivery) => (
                <TableRow key={delivery.id}>
                  <TableCell>{listenerLabel(delivery.listener)}</TableCell>
                  <TableCell>
                    <Chip size="small" variant="outlined" color={statusColor(delivery.status)} label={deliveryStatusLabel(delivery.status)} />
                  </TableCell>
                  <TableCell>{delivery.attempts}</TableCell>
                  <TableCell sx={{ maxWidth: 240, overflowWrap: 'anywhere' }}>{delivery.lastError}</TableCell>
                  <TableCell align="right">
                    {delivery.status === DeliveryStatus.Failed && (
                      <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
                        <PermissionButton
                          permission={PermissionKeys.EventsRetry}
                          size="small"
                          disabled={change.isPending}
                          onClick={() => change.mutate({ delivery, action: 'retry' })}
                        >
                          Retry
                        </PermissionButton>
                        <PermissionButton
                          permission={PermissionKeys.EventsRetry}
                          size="small"
                          color="error"
                          disabled={change.isPending}
                          onClick={() => change.mutate({ delivery, action: 'dismiss' })}
                        >
                          Dismiss
                        </PermissionButton>
                      </Stack>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Box>
      <Box>
        <Typography variant="subtitle2" gutterBottom>
          Content
        </Typography>
        <Box
          component="pre"
          aria-label="Event content"
          sx={{ m: 0, p: 1.5, bgcolor: 'background.subtle', borderRadius: 1, typography: 'caption', fontFamily: 'fontFamilyMono', overflowX: 'auto', maxHeight: 360 }}
        >
          {JSON.stringify(content, null, 2)}
        </Box>
        <Typography variant="caption" color="text.secondary">
          Correlation ID {event.correlationId ?? 'none'} · {event.module} outbox
        </Typography>
      </Box>
    </Stack>
  );
}