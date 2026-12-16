import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import type { ScopeLevelDto, SettingDefinitionDto, SettingNodeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { AdminLink, HrefButton } from '../../routing/adminLinks';
import { useAdminNavigate, usePageSearch } from '../../routing/adminPaths';
import { scopeHref } from '../../routing/addresses';
import { SEARCH_DEBOUNCE_MS, useDebouncedCallback } from '../list/debounce';
import { childLevels } from '../scopes/scopeTree';
import { useScopeLevels } from '../scopes/useScopeLevels';
import { SignedOutPanel } from '../session/components/SignedOutPanel';
import { useSession } from '../session/sessionQuery';
import { SettingValue } from './SettingValue';
import { typeText } from './settingDisplay';
import { CHILDREN_PAGE_SIZE, settingChainQueryOptions, settingChildrenQueryOptions, useSaveSetting } from './settingsQuery';
import type { SettingSearch } from './settingsSearch';
import { ValueEditor } from './ValueEditor';


/** Names of the scopes shown so far, by id, to say where an inherited value comes from. */
type Names = ReadonlyMap<string, string>;

/**
 * One setting over the tree, rooted at the tab's scope (GU-91, mockup 2): the scopes above it,
 * read-only and each a link to its own page for this setting; the tab's scope with its editor; and the
 * scopes below it, one list per level, paged and searchable, with the editor in the row.
 */
export function SettingPage({ settingKey }: { settingKey: string }) {
  const { me, isLoading } = useSession();
  const chain = useQuery({ ...settingChainQueryOptions(settingKey), enabled: me !== null });
  const navigate = useAdminNavigate();
  const overridesOnly = usePageSearch<SettingSearch>().overrides === true;

  if (isLoading) {
    return null;
  }
  if (!me) {
    return <SignedOutPanel />;
  }
  const back = (
    <AdminLink page="settings">
      ‹ Settings
    </AdminLink>
  );
  if (chain.isError) {
    return (
      <Paper sx={{ p: 3 }}>
        {back}
        <Box sx={{ mt: 2 }}>
          <ErrorPanel error={chain.error} title={`Could not load ${settingKey}`} />
        </Box>
      </Paper>
    );
  }
  if (!chain.data) {
    return <CircularProgress size={24} />;
  }

  const { definition } = chain.data;
  const nodes = chain.data.chain;
  const here = nodes[nodes.length - 1]!;
  const above = nodes.slice(0, -1);
  const names: Names = new Map(nodes.map((n) => [n.scopeId, n.name]));

  return (
    <Paper sx={{ p: 3 }}>
      {back}
      <Typography variant="h5" sx={{ mt: 1 }}>
        {definition.displayName}
      </Typography>
      <Typography variant="body2" color="text.secondary">
        {definition.key} · {typeText(definition)}
        {definition.defaultValue !== null && !definition.isSecret ? ` · Default ${definition.defaultValue}` : ''}
        {definition.isReadOnly ? ' · Read-only' : ''}
      </Typography>
      {definition.description && (
        <Typography variant="body2" color="text.secondary" gutterBottom>
          {definition.description}
        </Typography>
      )}

      {above.length > 0 && (
        <Section title={`Above ${here.name}`}>
          {above.map((node, index) => (
            <Row key={node.scopeId} node={node}>
              <NodeValue definition={definition} node={node} names={names} />
              <Box sx={{ flexGrow: 1 }} />
              {/* The same setting at that scope (GU-117): the scopes above it, nearest first, give its address */}
              <HrefButton
                size="small"
                endIcon={<OpenInNewIcon fontSize="small" />}
                href={scopeHref(node, above.slice(0, index).reverse(), `admin/settings/${settingKey}`) ?? '/'}
              >
                Open {node.name}
              </HrefButton>
            </Row>
          ))}
          <Typography variant="caption" color="text.secondary">
            Read-only here: open a scope to change its value (Ctrl-click opens a new tab).
          </Typography>
        </Section>
      )}

      <Section title={`Here: ${here.name}`}>
        <NodeRow definition={definition} settingKey={settingKey} node={here} names={names} alwaysEditing highlighted />
      </Section>

      {here.canHaveChildren && (
        <Section
          title={`Below ${here.name}`}
          action={
            <FormControlLabel
              control={
                <Switch
                  checked={overridesOnly}
                  onChange={(event) => void navigate({ search: { overrides: event.target.checked || undefined }, replace: true })}
                />
              }
              label="Only show overrides"
            />
          }
        >
          <ChildLevels definition={definition} settingKey={settingKey} parent={here} names={names} overridesOnly={overridesOnly} depth={0} />
        </Section>
      )}
    </Paper>
  );
}

function Section({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <Box sx={{ mt: 3 }}>
      <Stack direction="row" sx={{ alignItems: 'center', mb: 1 }}>
        <Typography variant="h6" sx={{ fontSize: 16, flexGrow: 1 }}>
          {title}
        </Typography>
        {action}
      </Stack>
      <Stack spacing={0.5}>{children}</Stack>
    </Box>
  );
}

function Row({ node, children, highlighted, indent = 0, toggle }: {
  node: SettingNodeDto;
  children: ReactNode;
  highlighted?: boolean;
  indent?: number;
  toggle?: ReactNode;
}) {
  return (
    <Stack
      direction="row"
      spacing={2}
      sx={{
        alignItems: 'center',
        px: 2,
        py: 1,
        pl: 2 + indent * 3,
        border: 1,
        borderColor: highlighted ? 'primary.main' : 'divider',
        borderRadius: 1,
        bgcolor: 'background.paper',
      }}
      role="group"
      aria-label={`${node.name} (${node.levelKey})`}
    >
      <Box sx={{ width: 28 }}>{toggle}</Box>
      <Box sx={{ width: 220, flexShrink: 0 }}>
        <Typography variant="body2" sx={{ fontWeight: 500 }}>
          {node.name}
        </Typography>
        <Typography variant="caption" color="text.secondary">
          {node.levelKey}
        </Typography>
      </Box>
      {children}
    </Stack>
  );
}

/** A row's value when it is not being edited: its own, inherited, not readable, or not allowed here. */
function NodeValue({ definition, node, names }: { definition: SettingDefinitionDto; node: SettingNodeDto; names: Names }) {
  if (!node.canRead) {
    return (
      <Typography variant="body2" color="text.secondary">
        {node.hasValue ? 'Set (you cannot read it)' : 'Not set'}
      </Typography>
    );
  }
  if (node.hasValue) {
    return (
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
        <SettingValue definition={definition} value={node.value} />
        <Typography variant="caption" color="text.secondary">
          set here
        </Typography>
      </Stack>
    );
  }
  const from = node.sourceLevelKey === null ? 'the default' : (node.sourceScopeId && names.get(node.sourceScopeId)) || node.sourceLevelKey;
  return (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
      {!node.levelAllowed && (
        <Typography variant="body2" color="text.secondary">
          Not set at this level ·
        </Typography>
      )}
      <Typography variant="body2" color="text.secondary">
        Inherits
      </Typography>
      <SettingValue definition={definition} value={node.effectiveValue} />
      <Typography variant="body2" color="text.secondary">
        from {from}
      </Typography>
    </Stack>
  );
}

/** A scope's row: its value, and when the caller may change it here, Set or the editor, and Clear. */
function NodeRow({ definition, settingKey, node, names, alwaysEditing, highlighted, indent, toggle }: {
  definition: SettingDefinitionDto;
  settingKey: string;
  node: SettingNodeDto;
  names: Names;
  alwaysEditing?: boolean;
  highlighted?: boolean;
  indent?: number;
  toggle?: ReactNode;
}) {
  const save = useSaveSetting();
  const editable = node.canEdit && node.levelAllowed && !definition.isReadOnly;
  // Clearing is its own right (settings.delete), not implied by setting a value (GU-118)
  const clearable = node.canDelete && node.hasValue && node.levelAllowed && !definition.isReadOnly;
  const [opened, setOpened] = useState(false);
  const editing = editable && (alwaysEditing || opened);
  const write = (value: string) =>
    save.mutate(
      { key: settingKey, value, levelId: node.levelId, scopeId: node.scopeId },
      { onSuccess: () => setOpened(false) },
    );

  return (
    <Row node={node} highlighted={highlighted} indent={indent} toggle={toggle}>
      {editing ? (
        <Stack sx={{ flexGrow: 1 }}>
          <ValueEditor
            key={`${node.valueId ?? 'none'}:${node.value ?? ''}`}
            definition={definition}
            value={node.value}
            hasValue={node.hasValue}
            busy={save.isPending}
            error={save.error}
            onSave={write}
            onClear={node.canDelete ? () => write('') : undefined}
            onCancel={alwaysEditing ? undefined : () => setOpened(false)}
          />
          {!node.hasValue && (
            <Box sx={{ mt: 0.5 }}>
              <NodeValue definition={definition} node={node} names={names} />
            </Box>
          )}
        </Stack>
      ) : (
        <>
          <NodeValue definition={definition} node={node} names={names} />
          <Box sx={{ flexGrow: 1 }} />
          {editable || clearable ? (
            <Stack direction="row" spacing={1}>
              {editable && (
                <Button size="small" onClick={() => setOpened(true)}>
                  {node.hasValue ? 'Change' : 'Set'}
                </Button>
              )}
              {clearable && (
                <Button size="small" disabled={save.isPending} onClick={() => write('')}>
                  Clear
                </Button>
              )}
            </Stack>
          ) : (
            node.canRead &&
            node.levelAllowed && (
              <Typography variant="caption" color="text.secondary">
                {definition.isReadOnly ? 'read-only' : 'you cannot change it here'}
              </Typography>
            )
          )}
        </>
      )}
      {!editing && save.isError && <ErrorPanel error={save.error} title={`Could not save ${definition.displayName}`} />}
    </Row>
  );
}

/** The lists under a scope, one per level that can sit under it. */
function ChildLevels({ definition, settingKey, parent, names, overridesOnly, depth }: {
  definition: SettingDefinitionDto;
  settingKey: string;
  parent: SettingNodeDto;
  names: Names;
  overridesOnly: boolean;
  depth: number;
}) {
  const levels = childLevels(useScopeLevels(), parent.levelKey);
  return (
    <>
      {levels.map((level) => (
        <ChildList
          key={level.key}
          definition={definition}
          settingKey={settingKey}
          parent={parent}
          level={level}
          names={names}
          overridesOnly={overridesOnly}
          depth={depth}
        />
      ))}
    </>
  );
}

function levelTitle(level: ScopeLevelDto, parent: SettingNodeDto, depth: number): string {
  const plural = level.key === parent.levelKey ? `Child ${level.name.toLowerCase()}s` : `${level.name}s`;
  return depth === 0 ? plural : `${plural} under ${parent.name}`;
}

/** One level's children of a scope: a page at a time, searchable when there is more than a page. */
function ChildList({ definition, settingKey, parent, level, names, overridesOnly, depth }: {
  definition: SettingDefinitionDto;
  settingKey: string;
  parent: SettingNodeDto;
  level: ScopeLevelDto;
  names: Names;
  overridesOnly: boolean;
  depth: number;
}) {
  const [typed, setTyped] = useState('');
  const [q, setQ] = useState<string | undefined>(undefined);
  const debounced = useDebouncedCallback((value: string) => setQ(value.trim() || undefined), SEARCH_DEBOUNCE_MS);
  const children = useInfiniteQuery(settingChildrenQueryOptions(settingKey, parent.levelKey, parent.scopeId, level.key, q, overridesOnly));
  const total = children.data?.pages[0]?.totalRecords ?? 0;
  const rows = children.data?.pages.flatMap((p) => p.items) ?? [];
  const searchable = total > CHILDREN_PAGE_SIZE || q !== undefined;

  return (
    <Box sx={{ pl: depth * 3 }} role="group" aria-label={levelTitle(level, parent, depth)}>
      <Stack direction="row" spacing={2} sx={{ alignItems: 'center', my: 1 }}>
        <Typography variant="body2" sx={{ fontWeight: 500 }}>
          {levelTitle(level, parent, depth)} · {children.isPending ? '…' : total.toLocaleString()}
        </Typography>
        {searchable && (
          <TextField
            size="small"
            placeholder={`Search ${level.name.toLowerCase()}s`}
            value={typed}
            onChange={(event) => {
              setTyped(event.target.value);
              debounced.call(event.target.value);
            }}
            sx={{ width: 240 }}
          />
        )}
      </Stack>
      {children.isError ? <ErrorPanel error={children.error} title={`Could not load the ${level.name.toLowerCase()}s`} /> : null}
      {!children.isPending && rows.length === 0 && !children.isError && (
        <Typography variant="body2" color="text.secondary" sx={{ pl: 2, mb: 1 }}>
          {q || overridesOnly ? 'Nothing matches.' : 'Nothing below.'}
        </Typography>
      )}
      <Stack spacing={0.5}>
        {rows.map((child) => (
          <ChildRow
            key={child.scopeId}
            definition={definition}
            settingKey={settingKey}
            node={child}
            names={names}
            overridesOnly={overridesOnly}
            depth={depth}
          />
        ))}
      </Stack>
      {children.hasNextPage && (
        <Button size="small" sx={{ mt: 0.5 }} loading={children.isFetchingNextPage} onClick={() => void children.fetchNextPage()}>
          Show more ({rows.length} of {total.toLocaleString()})
        </Button>
      )}
    </Box>
  );
}

function ChildRow({ definition, settingKey, node, names, overridesOnly, depth }: {
  definition: SettingDefinitionDto;
  settingKey: string;
  node: SettingNodeDto;
  names: Names;
  overridesOnly: boolean;
  depth: number;
}) {
  const [open, setOpen] = useState(false);
  const below: Names = new Map([...names, [node.scopeId, node.name]]);
  const toggle = node.canHaveChildren ? (
    <IconButton size="small" aria-label={open ? `Hide scopes under ${node.name}` : `Show scopes under ${node.name}`} onClick={() => setOpen(!open)}>
      {open ? <ExpandMoreIcon fontSize="small" /> : <ChevronRightIcon fontSize="small" />}
    </IconButton>
  ) : null;
  return (
    <>
      <NodeRow definition={definition} settingKey={settingKey} node={node} names={names} toggle={toggle} />
      {open && (
        <ChildLevels definition={definition} settingKey={settingKey} parent={node} names={below} overridesOnly={overridesOnly} depth={depth + 1} />
      )}
    </>
  );
}
