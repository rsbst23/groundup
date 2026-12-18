import { createFileRoute } from '@tanstack/react-router';
import { ApiError } from '../../api/errors';
import { IssuePage } from '../../features/issues/IssuePage';
import { splitIssueKey } from '../../features/issues/issueKeys';
import { AddressError } from '../../features/scopes/AddressError';
import { enterScope, resolveAddressQueryOptions } from '../../features/scopes/resolveAddress';
import { scopeKey } from '../../features/scopes/scopeTree';
import { sessionQueryOptions } from '../../features/session/sessionQuery';
import { HOST_ORGANIZATION, PROJECT_LEVEL } from '../../routing/addresses';

/**
 * An issue's own page (GU-92, D10): `/{slug}/browse/WEB-12`. The key's project is resolved as a project's address is
 * (in any case, old keys included) and becomes the tab's scope. A key that is not one, a project that does not
 * exist or one the person may not open answer as one page that does not exist.
 */
export const Route = createFileRoute('/$org/browse/$issueKey')({
  beforeLoad: async ({ params, context, preload }) => {
    const parts = splitIssueKey(params.issueKey);
    if (!parts) {
      throw new ApiError({ status: 404, message: `${params.issueKey} is not an issue key.` });
    }
    const tenant = params.org === HOST_ORGANIZATION ? null : params.org;
    const project = await context.queryClient.ensureQueryData(
      resolveAddressQueryOptions({ kind: 'scope', tenant, level: PROJECT_LEVEL, key: parts.projectKey }),
    );
    if (!preload) {
      // The organization's session too: its permissions (creating projects, delegating) decide buttons on these pages,
      // which would otherwise show as refused until it loads. prefetchQuery never throws
      await Promise.all([
        enterScope(context.queryClient, scopeKey(project.scope)),
        context.queryClient.prefetchQuery(sessionQueryOptions(scopeKey(context.organization.scope))),
      ]);
    }
    return { project };
  },
  component: function BrowseIssue() {
    const { organization, project } = Route.useRouteContext();
    const { issueKey } = Route.useParams();
    const navigate = Route.useNavigate();
    return (
      <IssuePage
        issueKey={issueKey}
        project={project}
        organization={organization}
        onKeyChanged={(key) => void navigate({ params: (current) => ({ ...current, issueKey: key }), replace: true })}
      />
    );
  },
  errorComponent: AddressError,
});
