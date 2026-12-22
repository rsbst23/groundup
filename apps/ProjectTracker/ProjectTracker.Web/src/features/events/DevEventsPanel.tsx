import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { setDeliveryPaused, setListenerFaults } from '../../api/events';
import { ErrorPanel } from '../../components/ErrorPanel';
import { devEventsQueryOptions, eventsKey } from './eventsQuery';

/**
 * Development only (GU-125): the demo's switches. Pause delivery (changes are saved and their events wait), then
 * resume; make a listener fail its next deliveries, to watch it retried and then delivered once.
 */
export function DevEventsPanel() {
  const queryClient = useQueryClient();
  const dev = useQuery(devEventsQueryOptions);
  const [listener, setListener] = useState('');
  const [count, setCount] = useState('2');
  const refresh = (data: Awaited<ReturnType<typeof setDeliveryPaused>>) => {
    queryClient.setQueryData(devEventsQueryOptions.queryKey, data);
    void queryClient.invalidateQueries({ queryKey: eventsKey });
  };
  const pause = useMutation({ mutationFn: setDeliveryPaused, onSuccess: refresh });
  const faults = useMutation({ mutationFn: (name: string) => setListenerFaults(name, Number(count)), onSuccess: refresh });

  if (dev.isError || !dev.data) {
    return null;
  }
  // The first listener until one is picked
  const chosen = listener || dev.data.listeners[0]?.listener || '';
  return (
    <Stack component="section" aria-label="Dev tools" spacing={1.5} sx={{ p: 2, mb: 2, border: 1, borderColor: 'warning.main', borderRadius: 1 }}>
      <Typography variant="subtitle2">Dev tools (Development only)</Typography>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ alignItems: { sm: 'center' } }}>
        <Button variant="outlined" loading={pause.isPending} onClick={() => pause.mutate(!dev.data.paused)}>
          {dev.data.paused ? 'Resume delivery' : 'Pause delivery'}
        </Button>
        {dev.data.paused && <Alert severity="warning" sx={{ py: 0 }}>Delivery is paused: new events wait.</Alert>}
      </Stack>
      {dev.data.listeners.length > 0 && (
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ alignItems: { sm: 'center' } }}>
          <TextField select size="small" label="Listener" value={chosen} onChange={(e) => setListener(e.target.value)} sx={{ minWidth: 220 }}>
            {dev.data.listeners.map((l) => (
              <MenuItem key={l.listener} value={l.listener}>
                {l.displayName}
                {l.failNext > 0 ? ` (fails next ${l.failNext})` : ''}
              </MenuItem>
            ))}
          </TextField>
          <TextField
            size="small"
            type="number"
            label="Fail the next"
            value={count}
            onChange={(e) => setCount(e.target.value)}
            slotProps={{ htmlInput: { min: 0, max: 10 } }}
            sx={{ width: 140 }}
          />
          <Button variant="outlined" loading={faults.isPending} onClick={() => faults.mutate(chosen)}>
            Make it fail
          </Button>
        </Stack>
      )}
      {(pause.isError || faults.isError) && <ErrorPanel error={pause.error ?? faults.error} title="Dev tools" />}
    </Stack>
  );
}