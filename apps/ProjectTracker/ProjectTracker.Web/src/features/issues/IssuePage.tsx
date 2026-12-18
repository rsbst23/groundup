import Button from '@mui/material/Button';
import Paper from '@mui/material/Paper';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useEffect } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { handlePlainClick } from '../scopes/scopeHref';
import { IssueDetail } from './IssueDetail';
import { issueQueryOptions } from './issuesQuery';

interface IssuePageProps {
  /** The key as in the address. */
  issueKey: string;
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
  /** The issue's stored key differs from the address (another case, or the project's old key): show the stored one. */
  onKeyChanged: (key: string) => void;
}

/** One issue on a page of its own (GU-92, R6.3, R6.4), with a way back to its project's list. */
export function IssuePage({ issueKey, project, organization, onKeyChanged }: IssuePageProps) {
  const router = useRouter();
  const issue = useQuery(issueQueryOptions(issueKey));
  const stored = issue.data?.key;
  useEffect(() => {
    if (stored && stored !== issueKey) {
      onKeyChanged(stored);
    }
    // Only a new answer or a new address matters; the callback is rebuilt on every render
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [stored, issueKey]);
  const list = scopeHref({ levelKey: PROJECT_LEVEL, key: project.scope.key }, [organization.scope, ...organization.chain], 'issues');
  const toList = () => list && void router.navigate({ href: list });
  return (
    <Paper sx={{ p: 3, maxWidth: 960 }}>
      <IssueDetail
        issueKey={issueKey}
        project={project}
        organization={organization}
        onDeleted={toList}
        actions={
          list && (
            <Button size="small" href={router.buildLocation({ to: list }).publicHref} onClick={(event) => handlePlainClick(event, toList)}>
              All issues of {project.scope.name}
            </Button>
          )
        }
      />
    </Paper>
  );
}
