import Button from '@mui/material/Button';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useInfiniteQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState, type ReactNode } from 'react';
import { listScopeChildren } from '../../api/scopes';
import type { ScopeItemDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { handlePlainClick } from '../scopes/scopeHref';
import { ScopeTagChips } from './ScopeTagChips';

const PAGE_SIZE = 50;

interface ScopeListPageProps {
  title: string;
  description: string;
  /** The scope whose children are listed, and their level. */
  parent: ScopeItemDto;
  childLevel: string;
  /** Each child's address (null when it has none). */
  hrefOf: (child: ScopeItemDto) => string | null;
  /** Shown above the list (for example New project). */
  actions?: ReactNode;
  /** A button at the end of a row (for example an enterprise organization's first admin), or nothing. */
  rowAction?: (child: ScopeItemDto) => ReactNode;
  emptyText: string;
}

/**
 * The scopes of one level under a scope (GU-117): a project list, the organizations under System.
 * Paged and searched by the API (by name, and for projects by key); a page at a time (Show more).
 */
export function ScopeListPage({ title, description, parent, childLevel, hrefOf, actions, rowAction, emptyText }: ScopeListPageProps) {
  const router = useRouter();
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const debounced = useDebouncedCallback((value: string) => setTerm(value), SEARCH_DEBOUNCE_MS);
  const children = useInfiniteQuery({
    queryKey: ['scopes', 'list', parent, childLevel, term] as const,
    queryFn: ({ pageParam, signal }) => listScopeChildren(parent, childLevel, pageParam, PAGE_SIZE, signal, term),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.pageNumber * last.pageSize < last.totalRecords ? last.pageNumber + 1 : undefined),
  });
  const rows = children.data?.pages.flatMap((p) => p.items) ?? [];
  const total = children.data?.pages[0]?.totalRecords ?? 0;

  return (
    <Paper sx={{ p: 3 }}>
      <Stack spacing={2}>
        <Typography variant="h5" component="h1">
          {title}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {description}
        </Typography>
        {actions}
        <TextField
          size="small"
          label="Search"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
            debounced.call(event.target.value);
          }}
          sx={{ maxWidth: 360 }}
        />
        {children.isError && <ErrorPanel error={children.error} title="Could not load the list" />}
        {children.isSuccess && rows.length === 0 && <Typography color="text.secondary">{term ? 'Nothing matches.' : emptyText}</Typography>}
        <List dense aria-label={title}>
          {rows.map((child) => {
            const href = hrefOf(child);
            const action = rowAction?.(child);
            return (
              <Stack key={child.scopeId} direction="row" sx={{ alignItems: 'center' }}>
                <ListItemButton
                  component="a"
                  disabled={href === null}
                  href={href ? router.buildLocation({ to: href }).publicHref : undefined}
                  onClick={(event: React.MouseEvent<HTMLElement>) => href && handlePlainClick(event, () => void router.navigate({ href }))}
                >
                  <ListItemText
                    primary={
                      <Stack component="span" direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                        <span>{child.name}</span>
                        <ScopeTagChips tags={child.tags} />
                      </Stack>
                    }
                    secondary={child.key ?? undefined}
                  />
                </ListItemButton>
                {action}
              </Stack>
            );
          })}
        </List>
        {children.hasNextPage && (
          <Button sx={{ alignSelf: 'flex-start' }} loading={children.isFetchingNextPage} onClick={() => void children.fetchNextPage()}>
            Show more ({(total - rows.length).toLocaleString()} more)
          </Button>
        )}
      </Stack>
    </Paper>
  );
}
