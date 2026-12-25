import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import List from '@mui/material/List';
import ListItem from '@mui/material/ListItem';
import ListItemText from '@mui/material/ListItemText';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useState, type FormEvent } from 'react';
import { fieldErrorsFor } from '../../api/errors';
import type { MyTenantDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { RouterLink } from '../../components/RouterLink';
import { CreateEnterprisePanel } from '../enterprise/CreateEnterprisePanel';
import { useSession } from '../session/sessionQuery';
import { useSessionActions } from '../session/useSessionActions';
import { CenteredPage } from '../signIn/CenteredPage';
import { organizationSlug } from './organizationSlug';

const MAX_NAME_LENGTH = 200;

/** The API's field for the name (POST /auth/organizations), in the casings it may answer with. */
const NAME_FIELDS = ['organizationName', 'OrganizationName', 'name'] as const;

/**
 * Create your organization (GU-167, design 7), as Jira's Create your site: where a signed-in person with no
 * organization lands, and the switcher's Create an organization. The person's organizations come first, then the form,
 * the enterprise way in when the deployment allows it, and what to do when waiting for an invitation.
 */
export function WelcomePage() {
  const { me, tenants, tenantsLoading } = useSession();
  const { createOrganization, switchTenant } = useSessionActions();
  const [name, setName] = useState('');
  const trimmed = name.trim();
  const tooLong = trimmed.length > MAX_NAME_LENGTH;
  const busy = createOrganization.isPending || switchTenant.isPending;
  const { byField } = fieldErrorsFor(createOrganization.error, NAME_FIELDS);
  const apiNameError = NAME_FIELDS.map((field) => byField[field]).find(Boolean) ?? null;
  const nameError = tooLong ? `At most ${MAX_NAME_LENGTH} characters.` : apiNameError;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (trimmed.length === 0 || tooLong || busy) {
      return;
    }
    // It becomes the session's organization, and the tab opens its For you
    createOrganization.mutate(trimmed, { onSuccess: (created) => switchTenant.mutate(created.id) });
  };

  if (!me) {
    return null;
  }

  return (
    <CenteredPage>
      <Stack spacing={3}>
        <Typography variant="h5" component="h1">
          Create your organization
        </Typography>

        {!tenantsLoading && tenants.length > 0 && <YourOrganizations tenants={tenants} />}

        <Stack component="form" spacing={2} onSubmit={submit} noValidate aria-label="Create your organization">
          <TextField
            label="Name"
            value={name}
            onChange={(event) => {
              setName(event.target.value);
              createOrganization.reset();
            }}
            error={nameError !== null}
            helperText={nameError ?? (trimmed ? `Its address: /${organizationSlug(trimmed)}` : 'Your team or company. You become its admin.')}
            slotProps={{ htmlInput: { maxLength: MAX_NAME_LENGTH + 1 } }}
            autoFocus
            fullWidth
          />
          <Button type="submit" variant="contained" loading={busy} disabled={trimmed.length === 0 || tooLong}>
            Create organization
          </Button>
          {createOrganization.isError && apiNameError === null && (
            <ErrorPanel error={createOrganization.error} title="Could not create the organization" />
          )}
          {switchTenant.isError && <ErrorPanel error={switchTenant.error} title="Could not open the organization" />}
        </Stack>

        <CreateEnterprisePanel isSystemAdmin={me.isSystemAdmin ?? false} bare />

        <Divider />
        <Stack spacing={0.5}>
          <Typography variant="subtitle2" component="h2">
            Waiting for an invitation?
          </Typography>
          <Typography variant="body2" color="text.secondary">
            Ask your administrator to invite {me.email}. The invitation's email brings you back.
          </Typography>
        </Stack>
      </Stack>
    </CenteredPage>
  );
}

/** The organizations the person is in already, each a link to its For you (as Atlassian lists your sites). */
function YourOrganizations({ tenants }: { tenants: MyTenantDto[] }) {
  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2" component="h2">
        Your organizations
      </Typography>
      <List dense disablePadding aria-label="Your organizations">
        {tenants.map((tenant) => (
          <ListItem key={tenant.id} disableGutters>
            <ListItemText
              primary={
                tenant.switchable && tenant.type !== 'enterprise' ? (
                  <RouterLink to="/$org/for-you" params={{ org: tenant.slug }}>
                    {tenant.name}
                  </RouterLink>
                ) : (
                  tenant.name
                )
              }
              secondary={tenant.switchable && tenant.type !== 'enterprise' ? `/${tenant.slug}` : tenant.subdomain ? `Sign in on ${tenant.subdomain}` : null}
            />
          </ListItem>
        ))}
      </List>
    </Stack>
  );
}
