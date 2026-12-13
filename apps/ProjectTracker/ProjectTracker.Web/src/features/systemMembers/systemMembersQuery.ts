import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query';
import { addMemberRole, addSystemMember, listGrantableRoles, listSystemMembers, removeMemberRole, removeSystemMember } from '../../api/members';
import type { ScopeTarget } from '../../api/members';
import type { EntityRefDto, MemberRoleDto, TenantMemberDto } from '../../api/types';
import type { ListState } from '../list/listSearch';
import { onSessionChanged, onSessionRefreshed } from '../session/sessionQuery';

/** Every System members query key starts with this. */
export const systemMembersKey = ['system-members'] as const;

/** The System scope (ScopeIds.System in the API). Roles are given there with `?level=system&scope=`. */
export const SYSTEM_SCOPE: ScopeTarget = { levelKey: 'system', scopeId: '00000000-0000-0000-0000-000000000001' };

/** One view of the System members. */
export function systemMembersQueryOptions(state: ListState) {
  return queryOptions({
    queryKey: [...systemMembersKey, state] as const,
    queryFn: ({ signal }) => listSystemMembers(state, signal),
    placeholderData: keepPreviousData,
  });
}

/** The System roles the caller may give. Only meaningful at the System scope (the API answers for the current scope). */
export function systemGrantableRolesQueryOptions(enabled: boolean) {
  return queryOptions({
    queryKey: [...systemMembersKey, 'grantable-roles'] as const,
    queryFn: ({ signal }) => listGrantableRoles(signal),
    enabled,
  });
}

/** Add by email, remove, and give or take away a System role. A change to yourself reloads the session. */
export function useSystemMemberActions(currentUserId: string | null) {
  const queryClient = useQueryClient();
  const afterChange = async (userId: string | null, endsAccess: boolean) => {
    if (userId !== null && userId === currentUserId) {
      await (endsAccess ? onSessionChanged(queryClient) : onSessionRefreshed(queryClient));
    }
    await queryClient.invalidateQueries({ queryKey: systemMembersKey });
  };
  return {
    add: useMutation({
      mutationFn: (email: string) => addSystemMember(email),
      onSuccess: (membership) => afterChange(membership.userId, false),
    }),
    remove: useMutation({
      mutationFn: (member: TenantMemberDto) => removeSystemMember(member.userId),
      onSuccess: (_, member) => afterChange(member.userId, true),
    }),
    addRole: useMutation({
      mutationFn: ({ member, role }: { member: TenantMemberDto; role: EntityRefDto }) =>
        addMemberRole(member.userId, role.id, SYSTEM_SCOPE),
      onSuccess: (_, { member }) => afterChange(member.userId, false),
    }),
    removeRole: useMutation({
      mutationFn: ({ member, role }: { member: TenantMemberDto; role: MemberRoleDto }) =>
        removeMemberRole(member.userId, role.roleId, SYSTEM_SCOPE),
      onSuccess: (_, { member }) => afterChange(member.userId, false),
    }),
  };
}
