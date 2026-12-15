import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { NewProjectForm } from './NewProjectForm';
import { ScopeListPage } from './ScopeListPage';

/**
 * The organization's projects (GU-117): the ones the person can open (every one for an admin), found
 * by name or key, and New project. The sidebar's View all and the gear's Projects open it.
 */
export function ProjectsPage({ organization }: { organization: ResolvedScopeDto }) {
  const chain = [organization.scope, ...organization.chain];
  return (
    <ScopeListPage
      title={`Projects in ${organization.scope.name}`}
      description="The projects you can open. Search by name or key."
      parent={organization.scope}
      childLevel={PROJECT_LEVEL}
      hrefOf={(project) => scopeHref(project, chain, 'issues')}
      actions={<NewProjectForm organization={organization} />}
      emptyText="No projects yet."
    />
  );
}