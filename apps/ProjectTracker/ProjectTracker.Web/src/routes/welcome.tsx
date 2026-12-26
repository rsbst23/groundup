import { createFileRoute } from '@tanstack/react-router';
import { WelcomePage } from '../features/welcome/WelcomePage';
import { requireSession } from '../routing/requireSession';

/**
 * Create your organization (GU-167): where a signed-in person with no organization lands, and the switcher's Create an
 * organization. Signed out, straight to the sign-in and back. A small centered page (the root leaves the shell out).
 */
export const Route = createFileRoute('/welcome')({
  beforeLoad: ({ context, location }) => requireSession(context.queryClient, location),
  component: WelcomePage,
});
