import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import LinearProgress from '@mui/material/LinearProgress';
import Link from '@mui/material/Link';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { Search, X } from 'lucide-react';
import { useEffect, useId, useMemo, useState, type KeyboardEvent, type MouseEvent } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { iconSize } from '../../theme/tokens';
import type { IssueDto } from '../../api/issues';
import { issuePageHref } from '../issues/issueKeys';
import { implicitRoleParent } from '../scopeAccess/scopeAccessQuery';
import { handlePlainClick } from '../scopes/scopeHref';
import { scopeKey } from '../scopes/scopeTree';
import { sessionQueryOptions, useSession } from '../session/sessionQuery';
import { useRecentIssues, useRecentProjects, type RecentIssue } from '../recent/recentStore';
import { organizationArea, personalArea, projectArea, systemArea } from '../shell/settingsAreas';
import { SearchRow } from './SearchRow';
import {
  allProjectsHref,
  buildGroups,
  fallbackHref,
  flatRows,
  moveHighlight,
  projectIssuesHref,
  type HighlightKey,
  type IssueRowInput,
  type RecentRowInput,
  type ProjectRowInput,
  type SearchRow as Row,
} from './searchModel';
import { commonPages, filterPages, searchPages } from './searchPages';
import { issueSearchQueryOptions, projectSearchQueryOptions, searchDelay } from './searchQueries';
import { useDebouncedValue } from './useDebouncedValue';
import { scopeHref } from '../../routing/addresses';

/** What the panel says. Kept in one place, ready for localization. */
const TEXT = {
  title: 'Search',
  label: 'Search',
  placeholder: 'Search issues, projects and pages',
  close: 'Close search',
  results: 'Search results',
  none: (text: string) => `No results for "${text}"`,
  count: (n: number) => (n === 1 ? '1 result' : `${n} results`),
  projectsError: 'Could not search projects.',
  issuesError: 'Could not search issues.',
  tryAgain: 'Try again',
  seeIssues: (text: string) => `See issues matching "${text}"`,
};

interface SearchPanelProps {
  organization: ResolvedScopeDto;
  /** The open project (also on its settings pages and an issue's page), for Enter's fallback and its pages. */
  project: ResolvedScopeDto | null;
  onClose: () => void;
}

/** A project of the list as a row needs it; one with no key has no address and is left out. */
function projectInput(organization: ResolvedScopeDto, project: { id: string; key?: string | null; name: string }): ProjectRowInput[] {
  const href = project.key ? projectIssuesHref(project.key, organization) : null;
  return href && project.key ? [{ id: project.id, key: project.key, name: project.name, href }] : [];
}

/** An issue of the results as a row needs it; one with no address is left out. */
/** A recent issue as a Recent row needs it (GU-122): its page, its key and title as when it was opened. */
function recentIssueInput(organization: ResolvedScopeDto, issue: RecentIssue): RecentRowInput[] {
  const href = issuePageHref([organization.scope, ...organization.chain], issue.key);
  return href ? [{ kind: 'issue', key: issue.key, title: issue.title, projectName: issue.projectName, href, viewedAt: issue.viewedAt }] : [];
}

function issueInput(organization: ResolvedScopeDto, issue: IssueDto): IssueRowInput[] {
  const href = issuePageHref([organization.scope, ...organization.chain], issue.key);
  return href ? [{ key: issue.key, title: issue.title, projectName: issue.projectName ?? '', href }] : [];
}

/**
 * Quick search's panel (GU-169, design 7), as Jira's: a combobox over groups of results. Before typing it shows the
 * recent projects and common pages; typing finds issues (by key or title), projects (by name or key) and the pages the person may open. The
 * arrow keys, Home and End move through every row, Enter opens the highlighted one, Escape closes.
 */
export function SearchPanel({ organization, project, onClose }: SearchPanelProps) {
  const router = useRouter();
  const phone = useMediaQuery('(max-width:599.95px)');
  const listId = useId();
  const [text, setText] = useState('');
  const [active, setActive] = useState<string | null>(null);
  const trimmed = text.trim();
  const settled = useDebouncedValue(trimmed, searchDelay);
  const organizationId = organization.scope.scopeId;

  // The pages the person may open: the same areas the settings menus show
  const { me } = useSession();
  const orgSession = useQuery({ ...sessionQueryOptions(scopeKey(organization.scope)), enabled: me !== null });
  const pages = useMemo(() => {
    const inProject = project !== null && me?.scope?.scopeId === project.scope.scopeId;
    return searchPages({
      forYouHref: scopeHref(organization.scope, organization.chain, 'for-you'),
      projectsHref: scopeHref(organization.scope, organization.chain, 'projects'),
      project: inProject ? projectArea(project.scope, project.chain, me, implicitRoleParent(me?.scope) !== null) : null,
      organization: orgSession.isSuccess ? organizationArea(organization.scope, organization.chain, orgSession.data ?? null) : null,
      personal: me ? personalArea() : null,
      system: me?.isSystemAdmin ? systemArea(me) : null,
    });
  }, [organization, project, me, orgSession.isSuccess, orgSession.data]);

  const recentProjects = useRecentProjects(me?.userId, organizationId);
  const recentIssues = useRecentIssues(me?.userId, organizationId);
  const projects = useQuery(projectSearchQueryOptions(organizationId, settled));
  const issues = useQuery(issueSearchQueryOptions(organizationId, settled));
  const searching = trimmed !== '' && (trimmed !== settled || projects.isFetching || issues.isFetching);

  // Enter with no row to open, and View all issues: the open project's issues with the text, or the Search results page
  const fallback = fallbackHref(trimmed, organization, project);

  const groups = useMemo(
    () =>
      buildGroups({
        text: trimmed,
        recent: [
          ...recentProjects.flatMap((p) => projectInput(organization, p).map((row) => ({ ...row, kind: 'project' as const, viewedAt: p.viewedAt }))),
          ...recentIssues.flatMap((i) => recentIssueInput(organization, i)),
        ],
        pages: trimmed === '' ? commonPages(pages) : filterPages(pages, trimmed),
        projects:
          trimmed !== '' && projects.data
            ? { items: projects.data.items.flatMap((p) => projectInput(organization, p)), total: projects.data.totalRecords }
            : null,
        issues:
          trimmed !== '' && issues.data
            ? { items: issues.data.items.flatMap((i) => issueInput(organization, i)), total: issues.data.totalRecords }
            : null,
        allIssuesHref: fallback,
        allProjectsHref: allProjectsHref(trimmed, organization),
      }),
    [trimmed, recentProjects, recentIssues, pages, projects.data, issues.data, organization, fallback],
  );
  const rows = flatRows(groups);
  const found = rows.findIndex((row) => row.id === active);
  // The first row is highlighted when the rows change (Requirement 4.2)
  const index = found >= 0 ? found : rows.length > 0 ? 0 : -1;
  const highlighted = index >= 0 ? rows[index]! : null;

  useEffect(() => {
    if (highlighted) {
      document.getElementById(highlighted.id)?.scrollIntoView({ block: 'nearest' });
    }
  }, [highlighted]);

  const go = (href: string) => {
    onClose();
    void router.navigate({ href });
  };
  const open = (event: MouseEvent<HTMLElement>, row: Row) => {
    handlePlainClick(event, () => go(row.href));
  };

  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp' || event.key === 'Home' || event.key === 'End') {
      event.preventDefault();
      const next = rows[moveHighlight(rows.length, index, event.key as HighlightKey)];
      if (next) {
        setActive(next.id);
      }
    } else if (event.key === 'Enter' && !event.nativeEvent.isComposing) {
      event.preventDefault();
      // While the text just typed is not searched yet, the rows are not its rows
      if (searching && trimmed !== settled) {
        return;
      }
      const href = highlighted?.href ?? fallback;
      if (href) {
        go(href);
      }
    }
  };

  const projectsFailed = trimmed !== '' && projects.isError;
  const issuesFailed = trimmed !== '' && issues.isError;
  const empty = trimmed !== '' && rows.length === 0 && !searching && !projectsFailed && !issuesFailed;

  return (
    <Dialog
      open
      onClose={onClose}
      fullScreen={phone}
      fullWidth
      maxWidth="sm"
      sx={{ '& .MuiDialog-container': { alignItems: 'flex-start' } }}
      slotProps={{ paper: { 'aria-label': TEXT.title, sx: phone ? {} : { mt: '10vh', maxHeight: '70vh' } } }}
    >
      <Box sx={{ p: 2, pb: 1, display: 'flex', alignItems: 'center', gap: 1 }}>
        <TextField
          autoFocus
          fullWidth
          size="small"
          label={TEXT.label}
          placeholder={TEXT.placeholder}
          value={text}
          onChange={(event) => {
            setText(event.target.value);
            setActive(null);
          }}
          onKeyDown={onKeyDown}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <Search size={iconSize.inline} aria-hidden />
                </InputAdornment>
              ),
            },
            htmlInput: {
              role: 'combobox',
              'aria-expanded': rows.length > 0,
              'aria-controls': listId,
              'aria-activedescendant': highlighted?.id,
              'aria-autocomplete': 'list',
              autoComplete: 'off',
              enterKeyHint: 'search',
            },
          }}
        />
        {phone && (
          <IconButton aria-label={TEXT.close} onClick={onClose}>
            <X size={iconSize.toolbar} />
          </IconButton>
        )}
      </Box>
      <Box sx={{ height: 2 }}>{searching && <LinearProgress aria-label="Searching" sx={{ height: 2 }} />}</Box>
      <Box sx={{ overflowY: 'auto', pb: 1 }}>
        <Box id={listId} role="listbox" aria-label={TEXT.results}>
          {groups.map((group) => (
            <Box key={group.title} role="group" aria-labelledby={`${listId}-${group.title}`}>
              <Typography id={`${listId}-${group.title}`} variant="overline" component="div" sx={{ px: 2, pt: 1.5, color: 'text.secondary' }}>
                {group.title}
              </Typography>
              {group.rows.map((row) => (
                <SearchRow key={row.id} row={row} query={trimmed} selected={row.id === highlighted?.id} onOpen={open} onHover={(r) => setActive(r.id)} />
              ))}
            </Box>
          ))}
        </Box>
        {issuesFailed && <GroupError message={TEXT.issuesError} onRetry={() => void issues.refetch()} />}
        {projectsFailed && <GroupError message={TEXT.projectsError} onRetry={() => void projects.refetch()} />}
        {empty && (
          <Box sx={{ px: 2, py: 2 }}>
            <Typography variant="body2" color="text.secondary">
              {TEXT.none(trimmed)}
            </Typography>
            {fallback && (
              <Link href={fallback} variant="body2" onClick={(event) => handlePlainClick(event, () => go(fallback))}>
                {TEXT.seeIssues(trimmed)}
              </Link>
            )}
          </Box>
        )}
      </Box>
      <Box aria-live="polite" role="status" sx={{ position: 'absolute', width: 1, height: 1, overflow: 'hidden', clip: 'rect(0 0 0 0)', whiteSpace: 'nowrap' }}>
        {trimmed !== '' && !searching ? TEXT.count(rows.length) : ''}
      </Box>
    </Dialog>
  );
}

/** One group's failure, in its place: what happened and a way to try again; the other groups still show. */
function GroupError({ message, onRetry }: { message: string; onRetry: () => void }) {
  return (
    <Box role="alert" sx={{ px: 2, py: 1.5, display: 'flex', alignItems: 'center', gap: 1 }}>
      <Typography variant="body2" sx={{ flex: 1 }}>
        {message}
      </Typography>
      <Button size="small" variant="outlined" onClick={onRetry}>
        {TEXT.tryAgain}
      </Button>
    </Box>
  );
}
