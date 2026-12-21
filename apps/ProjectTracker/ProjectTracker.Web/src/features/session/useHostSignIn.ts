import { useQuery } from '@tanstack/react-query';
import { getHostSignIn } from '../../api/auth';

/** How to sign in on this host (GU-69 part 2): it does not change while the page is open. */
export function useHostSignIn() {
  return useQuery({
    queryKey: ['auth', 'host'] as const,
    queryFn: ({ signal }) => getHostSignIn(signal),
    staleTime: Infinity,
  });
}
