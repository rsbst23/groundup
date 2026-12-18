import { useQuery } from '@tanstack/react-query';
import { getEnterpriseCreationOptions } from '../../api/enterprise';

/** Whether the signed-in person may create an enterprise organization now (GU-69), and the address pattern. */
export function useEnterpriseCreation(enabled = true) {
  return useQuery({
    queryKey: ['enterprise', 'creation'] as const,
    queryFn: ({ signal }) => getEnterpriseCreationOptions(signal),
    enabled,
    staleTime: 60_000,
  });
}
