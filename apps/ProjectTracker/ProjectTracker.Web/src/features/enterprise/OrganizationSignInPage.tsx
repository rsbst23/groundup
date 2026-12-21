import Alert from '@mui/material/Alert';
import FormControl from '@mui/material/FormControl';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormLabel from '@mui/material/FormLabel';
import Link from '@mui/material/Link';
import Paper from '@mui/material/Paper';
import Radio from '@mui/material/Radio';
import RadioGroup from '@mui/material/RadioGroup';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { fieldErrorsFor } from '../../api/errors';
import { getOrganizationSignIn, JoinPolicy, updateOrganizationSignIn, type OrganizationSignInDto } from '../../api/organizationSignIn';
import { ErrorPanel } from '../../components/ErrorPanel';
import { PermissionButton } from '../access/PermissionButton';
import { can, PermissionKeys } from '../access/permissions';
import { RequirePermission } from '../access/RequirePermission';
import { RequireTenant } from '../access/RequireTenant';
import { useSession } from '../session/sessionQuery';

const FIELDS = ['identityProviderAlias'] as const;
const QUERY_KEY = ['organization', 'sign-in'] as const;

/**
 * Organization › Sign-in (GU-69 part 2), for an enterprise organization: who may join at their first sign-in, the
 * company's sign-in that people are sent to, and the realm's console where the Tenant Admins connect it.
 */
export function OrganizationSignInPage() {
  return (
    <RequireTenant purpose="manage its sign-in">
      <RequirePermission permission={PermissionKeys.SignInRead}>
        <SignInSettings />
      </RequirePermission>
    </RequireTenant>
  );
}

function SignInSettings() {
  const { me, currentTenant } = useSession();
  const organizationName = currentTenant?.name ?? 'this organization';
  const [saved, setSaved] = useState(false);
  const settings = useQuery({ queryKey: [...QUERY_KEY, me?.tenantId], queryFn: ({ signal }) => getOrganizationSignIn(signal) });
  // Kept here: the form is made again from the saved values

  return (
    <Paper sx={{ p: 3, maxWidth: 760 }}>
      <Typography variant="h5" gutterBottom>
        Sign-in for {organizationName}
      </Typography>
      {settings.isLoading && <Typography color="text.secondary">Loading…</Typography>}
      {settings.isError && <ErrorPanel error={settings.error} title="Could not load the sign-in settings" />}
      {settings.data && (
        <SignInForm
          key={JSON.stringify(settings.data)}
          current={settings.data}
          canChange={can(me, PermissionKeys.SignInUpdate)}
          saved={saved}
          onSavedChange={setSaved}
        />
      )}
    </Paper>
  );
}

interface SignInFormProps {
  current: OrganizationSignInDto;
  canChange: boolean;
  saved: boolean;
  onSavedChange: (saved: boolean) => void;
}

function SignInForm({ current, canChange, saved, onSavedChange: setSaved }: SignInFormProps) {
  const queryClient = useQueryClient();
  const [joinPolicy, setJoinPolicy] = useState(current.joinPolicy);
  const [alias, setAlias] = useState(current.identityProviderAlias ?? '');
  const save = useMutation({
    mutationFn: () => updateOrganizationSignIn({ joinPolicy, identityProviderAlias: alias.trim() === '' ? null : alias.trim() }),
    onSuccess: async () => {
      setSaved(true);
      await queryClient.invalidateQueries({ queryKey: QUERY_KEY });
    },
  });
  const { byField } = fieldErrorsFor(save.error, FIELDS);
  const changed = joinPolicy !== current.joinPolicy || alias.trim() !== (current.identityProviderAlias ?? '');

  return (
    <Stack spacing={3}>
      <FormControl disabled={!canChange}>
        <FormLabel id="join-policy-label">Who can join at their first sign-in</FormLabel>
        <RadioGroup
          aria-labelledby="join-policy-label"
          value={String(joinPolicy)}
          onChange={(event) => {
            setSaved(false);
            setJoinPolicy(Number(event.target.value));
          }}
        >
          <FormControlLabel
            value={String(JoinPolicy.Open)}
            control={<Radio />}
            label="Anyone the company sign-in lets in (they get the organization's default role)"
          />
          <FormControlLabel value={String(JoinPolicy.PreRegisteredOnly)} control={<Radio />} label="Invited people only" />
        </RadioGroup>
      </FormControl>

      <TextField
        label="Company sign-in"
        size="small"
        value={alias}
        disabled={!canChange}
        onChange={(event) => {
          setSaved(false);
          save.reset();
          setAlias(event.target.value);
        }}
        error={Boolean(byField.identityProviderAlias)}
        helperText={
          byField.identityProviderAlias ??
          "The identity provider's alias in the realm's console (Identity providers). With it, sign-in goes straight to your company's sign-in; leave it empty for the realm's own sign-in page."
        }
        slotProps={{ htmlInput: { maxLength: 100 } }}
      />

      <Typography variant="body2">
        Your company's identity provider (Entra ID, Okta, and others) is connected in the realm's console, where you sign in
        with your account of this organization.
        {current.consoleUrl && (
          <>
            {' '}
            <Link href={current.consoleUrl} target="_blank" rel="noopener noreferrer">
              Open the realm's console
            </Link>
          </>
        )}
      </Typography>

      {saved && <Alert severity="success">Saved. The next sign-in uses it; members who already joined keep their access.</Alert>}
      {save.isError && !byField.identityProviderAlias && <ErrorPanel error={save.error} title="Could not save" placedFields={FIELDS} />}

      <PermissionButton
        permission={PermissionKeys.SignInUpdate}
        variant="contained"
        sx={{ alignSelf: 'flex-start' }}
        disabled={!changed}
        loading={save.isPending}
        onClick={() => save.mutate()}
      >
        Save
      </PermissionButton>
    </Stack>
  );
}
