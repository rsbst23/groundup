import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogContentText from '@mui/material/DialogContentText';
import DialogTitle from '@mui/material/DialogTitle';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import Paper from '@mui/material/Paper';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { FileText } from 'lucide-react';
import { useEffect, useState, type MouseEvent } from 'react';
import { ApiError } from '../../api/errors';
import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { iconSize } from '../../theme/tokens';
import { issuePageHref } from '../issues/issueKeys';
import { issueQueryOptions } from '../issues/issuesQuery';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { scopeInitial } from '../shell/identity';
import { projectQueryOptions } from '../shell/projectsQuery';
import { ScopeAvatar } from '../shell/ScopeAvatar';
import { clearRecent, forgetRecentIssue, forgetRecentProject, useRecentIssues, useRecentProjects, type RecentIssue, type RecentProject } from './recentStore';
import { viewedText } from './timeAgo';

/** What the page says. Kept in one place, ready for localization. */
const TEXT = {
  title: 'Recent',
  projects: 'Projects',
  issues: 'Issues',
  empty: 'Projects and issues you open show here.',
  clear: 'Clear recent',
  clearQuestion: 'Clear your recent projects and issues in this browser?',
  cancel: 'Cancel',
  confirm: 'Clear',
};

/** How often "Viewed … ago" is brought up to date while the page is open. */
const TICK_MS = 60_000;

/** The time now, a minute at a time, so "Viewed … ago" stays right on an open page. */
function useNow(): number {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), TICK_MS);
    return () => clearInterval(timer);
  }, []);
  return now;
}

/**
 * The Recent page (GU-122, Requirement 6), as Jira's: the projects and issues the person opened lately in this browser,
 * newest first, with when, and Clear recent. A row that is gone or closed to the person is left out and forgotten.
 */
export function RecentPage({ organization }: { organization: ResolvedScopeDto }) {
  const { me } = useSession();
  const organizationId = organization.scope.scopeId;
  const projects = useRecentProjects(me?.userId, organizationId);
  const issues = useRecentIssues(me?.userId, organizationId);
  const [confirming, setConfirming] = useState(false);
  const now = useNow();
  const empty = projects.length === 0 && issues.length === 0;

  return (
    <Paper sx={{ p: 3 }} component="section" aria-labelledby="recent-title">
      <Stack spacing={2}>
        <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
          <Typography id="recent-title" variant="h5" component="h1">
            {TEXT.title}
          </Typography>
          {!empty && (
            <Button variant="outlined" size="small" onClick={() => setConfirming(true)}>
              {TEXT.clear}
            </Button>
          )}
        </Stack>
        {empty && (
          <Typography variant="body2" color="text.secondary">
            {TEXT.empty}
          </Typography>
        )}
        {projects.length > 0 && (
          <Section id="recent-projects" title={TEXT.projects}>
            {projects.map((p) => (
              <ProjectRow key={p.id} organization={organization} entry={p} now={now} />
            ))}
          </Section>
        )}
        {issues.length > 0 && (
          <Section id="recent-issues" title={TEXT.issues}>
            {issues.map((i) => (
              <IssueRow key={i.id} organization={organization} entry={i} now={now} />
            ))}
          </Section>
        )}
      </Stack>
      <Dialog open={confirming} onClose={() => setConfirming(false)} aria-labelledby="clear-recent-title">
        <DialogTitle id="clear-recent-title">{TEXT.clear}</DialogTitle>
        <DialogContent>
          <DialogContentText>{TEXT.clearQuestion}</DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirming(false)}>{TEXT.cancel}</Button>
          <Button
            variant="contained"
            color="error"
            onClick={() => {
              if (me?.userId) {
                clearRecent(me.userId, organizationId);
              }
              setConfirming(false);
            }}
          >
            {TEXT.confirm}
          </Button>
        </DialogActions>
      </Dialog>
    </Paper>
  );
}

/** A region named by its heading, with its list. */
function Section({ id, title, children }: { id: string; title: string; children: React.ReactNode }) {
  return (
    <Stack component="section" aria-labelledby={id} spacing={0.5}>
      <Typography id={id} variant="overline" component="h2" color="text.secondary">
        {title}
      </Typography>
      <List dense disablePadding aria-labelledby={id}>
        {children}
      </List>
    </Stack>
  );
}

/** A row's link: a plain click is handled by the app, a middle or Ctrl click opens a new tab. */
function useGo() {
  const router = useRouter();
  return (href: string) => ({
    href: router.buildLocation({ to: href }).publicHref,
    onClick: (event: MouseEvent<HTMLElement>) => handlePlainClick(event, () => void router.navigate({ href })),
  });
}

/** A recent project: asked for by its id (its name and key as now); one gone or closed to the person is forgotten. */
function ProjectRow({ organization, entry, now }: { organization: ResolvedScopeDto; entry: RecentProject; now: number }) {
  const { me } = useSession();
  const go = useGo();
  const project = useQuery(projectQueryOptions(entry.id));
  const gone = project.error instanceof ApiError && project.error.status === 404;
  useEffect(() => {
    if (gone && me?.userId) {
      forgetRecentProject(me.userId, organization.scope.scopeId, entry.id);
    }
  }, [gone, me?.userId, organization.scope.scopeId, entry.id]);
  const key = project.data?.key ?? entry.key;
  const name = project.data?.name ?? entry.name;
  const href = scopeHref({ levelKey: PROJECT_LEVEL, key }, [organization.scope, ...organization.chain], 'issues');
  if (gone || !href) {
    return null;
  }
  return (
    <ListItemButton component="a" {...go(href)}>
      <ListItemIcon sx={{ minWidth: 36 }}>
        <ScopeAvatar id={entry.id} letters={scopeInitial(name)} size={24} />
      </ListItemIcon>
      <ListItemText primary={name} secondary={key} slotProps={{ secondary: { sx: { fontFamily: 'fontFamilyMono' } } }} />
      <Typography variant="caption" color="text.secondary" sx={{ ml: 2, flexShrink: 0 }}>
        {viewedText(entry.viewedAt, now)}
      </Typography>
    </ListItemButton>
  );
}

/** A recent issue: asked for by its key (its title as now); one gone or closed to the person is forgotten. */
function IssueRow({ organization, entry, now }: { organization: ResolvedScopeDto; entry: RecentIssue; now: number }) {
  const { me } = useSession();
  const go = useGo();
  const issue = useQuery(issueQueryOptions(entry.key));
  const gone = issue.error instanceof ApiError && issue.error.status === 404;
  useEffect(() => {
    if (gone && me?.userId) {
      forgetRecentIssue(me.userId, organization.scope.scopeId, { id: entry.id });
    }
  }, [gone, me?.userId, organization.scope.scopeId, entry.id]);
  const key = issue.data?.key ?? entry.key;
  const href = issuePageHref([organization.scope, ...organization.chain], key);
  if (gone || !href) {
    return null;
  }
  return (
    <ListItemButton component="a" {...go(href)}>
      <ListItemIcon sx={{ minWidth: 36, color: 'text.secondary' }}>
        <FileText size={iconSize.inline} />
      </ListItemIcon>
      <ListItemText
        primary={
          <>
            <Typography component="span" variant="body2" sx={{ fontFamily: 'fontFamilyMono', mr: 1 }}>
              {key}
            </Typography>
            {issue.data?.title ?? entry.title}
          </>
        }
        secondary={issue.data?.projectName ?? entry.projectName}
      />
      <Typography variant="caption" color="text.secondary" sx={{ ml: 2, flexShrink: 0 }}>
        {viewedText(entry.viewedAt, now)}
      </Typography>
    </ListItemButton>
  );
}
