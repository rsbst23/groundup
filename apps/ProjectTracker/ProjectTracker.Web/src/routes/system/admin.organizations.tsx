import Button from '@mui/material/Button';
import { createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import type { ScopeItemDto } from '../../api/types';
import { CreateEnterpriseOrganizationDialog } from '../../features/enterprise/CreateEnterpriseOrganizationDialog';
import { FirstAdminInvitationDialog } from '../../features/enterprise/FirstAdminInvitationDialog';
import { useEnterpriseCreation } from '../../features/enterprise/useEnterpriseCreation';
import { ScopeListPage } from '../../features/shell/ScopeListPage';
import { hasTag, SCOPE_TAG } from '../../features/shell/scopeTags';
import { scopeHref } from '../../routing/addresses';

/**
 * System › Organizations (GU-117): every organization, opening its administration. GU-69: New enterprise
 * organization when the API allows it, and each enterprise organization's first-admin invitation.
 */
export const Route = createFileRoute('/system/admin/organizations')({
  component: function Organizations() {
    const { system } = Route.useRouteContext();
    const creation = useEnterpriseCreation();
    const [creating, setCreating] = useState(false);
    const [firstAdminOf, setFirstAdminOf] = useState<ScopeItemDto | null>(null);
    return (
      <>
        <ScopeListPage
          title="Organizations"
          description="Every top-level organization. Open one to administer it."
          parent={system.scope}
          childLevel="tenant"
          hrefOf={(organization) => scopeHref(organization, [system.scope], 'admin/members')}
          actions={
            creation.data?.allowed ? (
              <Button variant="contained" sx={{ alignSelf: 'flex-start' }} onClick={() => setCreating(true)}>
                New enterprise organization
              </Button>
            ) : undefined
          }
          rowAction={(organization) =>
            hasTag(organization.tags, SCOPE_TAG.enterprise) && !hasTag(organization.tags, SCOPE_TAG.provisioning) ? (
              <Button size="small" sx={{ flexShrink: 0 }} onClick={() => setFirstAdminOf(organization)}>
                First admin
              </Button>
            ) : null
          }
          emptyText="No organizations yet."
        />
        {creating && <CreateEnterpriseOrganizationDialog addressPattern={creation.data?.addressPattern ?? null} onClose={() => setCreating(false)} />}
        {firstAdminOf && (
          <FirstAdminInvitationDialog
            tenantId={firstAdminOf.scopeId}
            organizationName={firstAdminOf.name}
            onClose={() => setFirstAdminOf(null)}
          />
        )}
      </>
    );
  },
});
