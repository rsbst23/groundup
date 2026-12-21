import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { addressOf, createEnterpriseOrganization, suggestSlug } from '../../api/enterprise';
import { fieldErrorsFor } from '../../api/errors';
import { CopyLinkField } from '../../components/CopyLinkField';
import { ErrorPanel } from '../../components/ErrorPanel';
import { createdByMeKey } from './useEnterpriseCreation';

/** The API's limits (CreateEnterpriseOrganizationDtoValidator). */
const NAME_MAX = 200;
const SLUG_MAX = 63;
const EMAIL_MAX = 320;
const FIELDS = ['name', 'slug', 'firstAdminEmail'] as const;

interface CreateEnterpriseOrganizationDialogProps {
  /** An organization's address with a {slug} placeholder, from the creation options. */
  addressPattern: string | null;
  onClose: () => void;
}

/**
 * Creates an enterprise organization (GU-69): its name, a slug suggested from the name (its host, shown as the
 * address) that the person can change, and its first admin's email. The organization gets its own sign-in realm and
 * its first admin an invitation with a link on its host; the creator does not become a member. Mounted only while
 * open, so each opening starts empty.
 */
export function CreateEnterpriseOrganizationDialog({ addressPattern, onClose }: CreateEnterpriseOrganizationDialogProps) {
  const queryClient = useQueryClient();
  const [name, setName] = useState('');
  const [slug, setSlug] = useState('');
  const [email, setEmail] = useState('');
  // Once the person types a slug, the name no longer replaces it
  const slugEdited = useRef(false);
  const create = useMutation({
    mutationFn: () => createEnterpriseOrganization({ name: name.trim(), slug: slug.trim(), firstAdminEmail: email.trim() }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['scopes'] });
      await queryClient.invalidateQueries({ queryKey: createdByMeKey });
    },
  });
  const { byField } = fieldErrorsFor(create.error, FIELDS);
  const created = create.data;
  const address = addressOf(addressPattern, slug.trim());
  const ready = name.trim() !== '' && slug.trim() !== '' && email.trim() !== '';

  return (
    <Dialog open onClose={create.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="create-enterprise-title">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (ready && !created) {
            create.mutate();
          }
        }}
      >
        <DialogTitle id="create-enterprise-title">New enterprise organization</DialogTitle>
        <DialogContent>
          {created ? (
            <Stack spacing={2} sx={{ mt: 1 }}>
              <Alert severity="success">
                Enterprise organization {created.name} created.{' '}
                {created.firstAdminInvitationSent
                  ? `An invitation was sent to its first admin, ${created.firstAdminEmail}.`
                  : `The invitation to ${created.firstAdminEmail} could not be sent; resend it from the organization's First admin.`}
              </Alert>
              <Typography variant="body2">
                Its address: <strong>{created.address}</strong>. Its people sign in there, with the organization's own sign-in.
              </Typography>
              <Typography variant="body2">
                Send this link to the first admin. It is not shown again, and it works only for their email; the
                organization's <strong>First admin</strong> › <strong>Resend</strong> gives a new one.
              </Typography>
              <CopyLinkField url={created.firstAdminAcceptUrl} label="First admin's link" />
            </Stack>
          ) : (
            <Stack spacing={2} sx={{ mt: 1 }}>
              <Typography variant="body2" color="text.secondary">
                It gets its own sign-in (an identity provider realm), so its accounts are separate from every other
                organization's. You do not become a member: its first admin gets an invitation link, which you can also send them yourself.
              </Typography>
              <TextField
                label="Organization name"
                size="small"
                autoFocus
                value={name}
                onChange={(event) => {
                  create.reset();
                  setName(event.target.value);
                  if (!slugEdited.current) {
                    setSlug(suggestSlug(event.target.value));
                  }
                }}
                error={Boolean(byField.name)}
                helperText={byField.name}
                slotProps={{ htmlInput: { maxLength: NAME_MAX } }}
              />
              <TextField
                label="Slug"
                size="small"
                value={slug}
                onChange={(event) => {
                  create.reset();
                  slugEdited.current = true;
                  setSlug(event.target.value.toLowerCase());
                }}
                error={Boolean(byField.slug)}
                helperText={byField.slug ?? (address ? `Its address: ${address}` : 'Lower-case letters, digits and hyphens.')}
                slotProps={{ htmlInput: { maxLength: SLUG_MAX } }}
              />
              <TextField
                label="First admin's email"
                size="small"
                type="email"
                value={email}
                onChange={(event) => {
                  create.reset();
                  setEmail(event.target.value);
                }}
                error={Boolean(byField.firstAdminEmail)}
                helperText={byField.firstAdminEmail ?? 'They get an invitation to sign up in the organization and become its Tenant Admin.'}
                slotProps={{ htmlInput: { maxLength: EMAIL_MAX } }}
              />
              {create.isError && <ErrorPanel error={create.error} title="Could not create the organization" placedFields={FIELDS} />}
            </Stack>
          )}
        </DialogContent>
        <DialogActions>
          {created ? (
            <Button variant="contained" onClick={onClose}>
              Done
            </Button>
          ) : (
            <>
              <Button onClick={onClose} disabled={create.isPending}>
                Cancel
              </Button>
              <Button type="submit" variant="contained" disabled={!ready} loading={create.isPending}>
                Create
              </Button>
            </>
          )}
        </DialogActions>
      </form>
    </Dialog>
  );
}
