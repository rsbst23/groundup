import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import IconButton from '@mui/material/IconButton';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useMemo, useState, useSyncExternalStore } from 'react';
import { getScopeTree, listScopeChildren, searchScopeTree } from '../api/scopes';
import type { ScopeLevelDto, ScopeTreeNodeDto } from '../api/types';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../features/list/debounce';
import { closeScopePicker, isScopePickerOpen, subscribeScopePicker } from '../features/scopes/scopePickerRequest';
import {
  ancestorKeys,
  childLevels,
  childNodes,
  mergeNodes,
  scopeKey,
  visibleRows,
  type TreeRow,
} from '../features/scopes/scopeTree';
import { scopeLevelsQueryOptions } from '../features/scopes/useScopeLevels';
import { useSession } from '../features/session/sessionQuery';
import { useSessionActions } from '../features/session/useSessionActions';
import { WORKSPACE_LEVEL } from '../api/workspaces';
import { ErrorPanel } from './ErrorPanel';
import { NewWorkspaceForm } from './NewWorkspaceForm';

/** The shortest search the API answers. */
const MIN_SEARCH = 2;

/**
 * The scope picker (GU-105 task 13, mockup 1): a tree of the scopes the user may enter, opened on the
 * path to the current scope, with a search over every level. A branch loads its children when it is
 * opened. Names the user may not enter (shown only because they lead to one they may) are grey.
 * Clicking a name enters that scope; the page then reloads its data for it.
 */
export function ScopePickerDialog() {
  const open = useSyncExternalStore(subscribeScopePicker, isScopePickerOpen);
  const { me } = useSession();
  if (!open || !me) {
    return null;
  }
  // The organization a new workspace goes into: the session's tenant (the scope itself or above it)
  const organization = me.scope ? [me.scope, ...me.scope.chain].find((s) => s.levelKey === 'tenant') : undefined;
  return <PickerContent currentKey={me.scope ? scopeKey(me.scope) : null} organizationName={organization?.name ?? null} />;
}

function PickerContent({ currentKey, organizationName }: { currentKey: string | null; organizationName: string | null }) {
  const { switchScope } = useSessionActions();
  const tree = useQuery({ queryKey: ['scopes', 'tree'], queryFn: ({ signal }) => getScopeTree(signal) });
  const levels = useQuery(scopeLevelsQueryOptions);
  const branches = useBranches(tree.data, levels.data ?? [], currentKey);

  const [text, setText] = useState('');
  const [creating, setCreating] = useState(false);
  const canCreateWorkspace = organizationName !== null && (levels.data ?? []).some((l) => l.key === WORKSPACE_LEVEL);
  const [term, setTerm] = useState('');
  const debounced = useDebouncedCallback((value: string) => setTerm(value.trim()), SEARCH_DEBOUNCE_MS);
  const searching = term.length >= MIN_SEARCH;
  const search = useQuery({
    queryKey: ['scopes', 'tree', 'search', term],
    queryFn: ({ signal }) => searchScopeTree(term, signal),
    enabled: searching,
  });

  // A search shows its matches with every branch leading to them open
  const rows = useMemo(() => {
    if (searching) {
      const found = mergeNodes(new Map(), search.data ?? []);
      return visibleRows(found, new Set(found.keys()));
    }
    return visibleRows(branches.nodes, branches.open);
  }, [searching, search.data, branches.nodes, branches.open]);

  const enter = (node: ScopeTreeNodeDto) =>
    switchScope.mutate({ levelKey: node.levelKey, scopeId: node.scopeId }, { onSuccess: () => closeScopePicker() });

  const loading = searching ? search.isLoading : tree.isLoading || levels.isLoading;
  const error = searching ? search.error : (tree.error ?? levels.error ?? branches.error);

  return (
    <Dialog open onClose={closeScopePicker} fullWidth maxWidth="sm">
      <DialogTitle>Change scope</DialogTitle>
      <DialogContent>
        <TextField
          autoFocus
          fullWidth
          size="small"
          placeholder="Search by name"
          value={text}
          onChange={(event) => {
            setText(event.target.value);
            debounced.call(event.target.value);
          }}
          helperText={text.trim().length > 0 && text.trim().length < MIN_SEARCH ? `Type at least ${MIN_SEARCH} characters.` : ' '}
        />
        {loading && <CircularProgress size={24} sx={{ display: 'block', mx: 'auto', my: 2 }} />}
        {error ? <ErrorPanel error={error} title="Could not load the scopes" /> : null}
        {!loading && rows.length === 0 && (
          <Typography variant="body2" color="text.secondary" sx={{ my: 2 }}>
            {searching ? 'No scope you can enter matches.' : 'There is nowhere to go yet.'}
          </Typography>
        )}
        <List dense disablePadding>
          {rows.map((row) => (
            <TreeRowItem
              key={row.key}
              row={row}
              searching={searching}
              isCurrent={row.key === currentKey}
              isOpen={branches.open.has(row.key)}
              isLoadingBranch={branches.loading.has(row.key)}
              hasChildLevels={childLevels(levels.data ?? [], row.node.levelKey).length > 0}
              isEmptyBranch={branches.empty.has(row.key)}
              disabled={switchScope.isPending}
              onToggle={() => branches.toggle(row.node)}
              onEnter={() => enter(row.node)}
            />
          ))}
        </List>
        {switchScope.isError && <ErrorPanel error={switchScope.error} title="Could not go there" />}
        {creating && organizationName && <NewWorkspaceForm organizationName={organizationName} onDone={closeScopePicker} />}
      </DialogContent>
      <DialogActions>
        {canCreateWorkspace && !creating && (
          <Button onClick={() => setCreating(true)} sx={{ mr: 'auto' }}>
            New workspace
          </Button>
        )}
        <Button onClick={closeScopePicker}>Close</Button>
      </DialogActions>
    </Dialog>
  );
}

interface TreeRowItemProps {
  row: TreeRow;
  searching: boolean;
  isCurrent: boolean;
  isOpen: boolean;
  isLoadingBranch: boolean;
  hasChildLevels: boolean;
  isEmptyBranch: boolean;
  disabled: boolean;
  onToggle: () => void;
  onEnter: () => void;
}

function TreeRowItem(props: TreeRowItemProps) {
  const { row, searching, isCurrent, isOpen, isLoadingBranch, hasChildLevels, isEmptyBranch, disabled, onToggle, onEnter } = props;
  const { node } = row;
  const canToggle = !searching && hasChildLevels && !isEmptyBranch;
  const label = (
    <ListItemText
      primary={node.name}
      secondary={node.levelKey}
      slotProps={{
        primary: { sx: { fontWeight: isCurrent ? 500 : undefined, color: node.canEnter ? undefined : 'text.disabled' } },
        secondary: { sx: { fontSize: 12 } },
      }}
    />
  );
  return (
    <ListItem
      disablePadding
      sx={{ pl: row.depth * 2.5, bgcolor: isCurrent ? 'action.selected' : undefined }}
      secondaryAction={
        isCurrent ? (
          <Typography variant="caption" color="primary">
            CURRENT
          </Typography>
        ) : undefined
      }
    >
      <Box sx={{ width: 32, display: 'flex', justifyContent: 'center' }}>
        {isLoadingBranch ? (
          <CircularProgress size={16} />
        ) : canToggle ? (
          <IconButton size="small" aria-label={isOpen ? `Close ${node.name}` : `Open ${node.name}`} onClick={onToggle}>
            {isOpen ? <ExpandMoreIcon fontSize="small" /> : <ChevronRightIcon fontSize="small" />}
          </IconButton>
        ) : null}
      </Box>
      {node.canEnter && !isCurrent ? (
        <ListItemButton disabled={disabled} onClick={onEnter} sx={{ py: 0.25 }}>
          {label}
        </ListItemButton>
      ) : (
        <Box sx={{ px: 2, py: 0.25, flexGrow: 1 }} title={node.canEnter ? undefined : 'You cannot enter this; it leads to scopes you can.'}>
          {label}
        </Box>
      )}
    </ListItem>
  );
}

/**
 * The tree's nodes, which branches are open, and loading a branch's children on first open (one
 * request per level that can sit under it). The path to the current scope starts open; the user's
 * own openings and closings are kept on top of that.
 */
function useBranches(initial: ScopeTreeNodeDto[] | undefined, levels: ScopeLevelDto[], currentKey: string | null) {
  const [loadedNodes, setLoadedNodes] = useState<ScopeTreeNodeDto[]>([]);
  const [toggled, setToggled] = useState<Map<string, boolean>>(new Map());
  const [loaded, setLoaded] = useState<Set<string>>(new Set());
  const [loading, setLoading] = useState<Set<string>>(new Set());
  const [empty, setEmpty] = useState<Set<string>>(new Set());
  const [error, setError] = useState<unknown>(null);

  const nodes = useMemo(() => mergeNodes(mergeNodes(new Map(), initial ?? []), loadedNodes), [initial, loadedNodes]);
  const open = useMemo(() => {
    const keys = new Set(currentKey ? ancestorKeys(nodes, currentKey) : []);
    for (const [key, isOpen] of toggled) {
      if (isOpen) {
        keys.add(key);
      } else {
        keys.delete(key);
      }
    }
    return keys;
  }, [nodes, currentKey, toggled]);

  const without = (set: Set<string>, key: string) => new Set([...set].filter((k) => k !== key));

  const toggle = async (node: ScopeTreeNodeDto) => {
    const key = scopeKey(node);
    const opening = !open.has(key);
    setToggled((previous) => new Map(previous).set(key, opening));
    if (!opening || loaded.has(key)) {
      return;
    }
    setLoading((previous) => new Set(previous).add(key));
    try {
      const pages = await Promise.all(childLevels(levels, node.levelKey).map((level) => listScopeChildren(node, level.key)));
      const children = pages.flatMap((page) => childNodes(node, page.items));
      setLoadedNodes((previous) => [...previous, ...children]);
      setLoaded((previous) => new Set(previous).add(key));
      const known = [...nodes.values()].some((n) => n.parentLevelKey === node.levelKey && n.parentScopeId === node.scopeId);
      if (children.length === 0 && !known) {
        setEmpty((previous) => new Set(previous).add(key));
      }
    } catch (caught) {
      setError(caught);
      setToggled((previous) => new Map(previous).set(key, false));
    } finally {
      setLoading((previous) => without(previous, key));
    }
  };

  return { nodes, open, loading, empty, error, toggle };
}