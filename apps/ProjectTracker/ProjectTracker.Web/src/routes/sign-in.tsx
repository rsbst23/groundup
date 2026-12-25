import { createFileRoute } from '@tanstack/react-router';
import { SignInPage } from '../features/signIn/SignInPage';
import { signInSearchSchema } from '../features/session/signInState';

/**
 * The sign-in page (GU-167): where every sign-in returns, and what a signed-out person sees after a sign-out or a
 * refused sign-in. It needs no session, and has no top bar or sidebar (the root leaves the shell out).
 */
export const Route = createFileRoute('/sign-in')({
  validateSearch: signInSearchSchema,
  component: SignInRoute,
});

function SignInRoute() {
  return <SignInPage search={Route.useSearch()} />;
}
