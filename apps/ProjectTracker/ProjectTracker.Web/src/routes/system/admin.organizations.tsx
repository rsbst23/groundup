import { createFileRoute } from '@tanstack/react-router';
import { ScopeListPage } from '../../features/shell/ScopeListPage';
import { scopeHref } from '../../routing/addresses';

/** System › Organizations (GU-117): every organization, opening its administration. */
export const Route = createFileRoute('/system/admin/organizations')({
  component: function Organizations() {
    const { system } = Route.useRouteContext();
    return (
      <ScopeListPage
        title="Organizations"
        description="Every top-level organization. Open one to administer it."
        parent={system.scope}
        childLevel="tenant"
        hrefOf={(organization) => scopeHref(organization, [system.scope], 'admin/members')}
        emptyText="No organizations yet."
      />
    );
  },
});