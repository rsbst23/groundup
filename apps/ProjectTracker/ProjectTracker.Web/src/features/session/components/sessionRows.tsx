import TableCell from '@mui/material/TableCell';
import TableRow from '@mui/material/TableRow';
import Typography from '@mui/material/Typography';
import type { ReactNode } from 'react';

/** A UTC ISO time in local time, with the UTC value on hover. */
export function Time({ value }: { value: string | null }) {
  if (!value) {
    return (
      <Typography variant="body2" color="text.secondary">
        not in the token
      </Typography>
    );
  }
  return <span title={value}>{new Date(value).toLocaleString()}</span>;
}

/** A labelled row of the session's tables (its label is the row's name for tests and screen readers). */
export function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <TableRow>
      <TableCell component="th" sx={{ width: 180, fontWeight: 500 }}>
        {label}
      </TableCell>
      <TableCell>{children}</TableCell>
    </TableRow>
  );
}
