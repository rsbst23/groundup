import { useRouterState } from '@tanstack/react-router';
import { areaForRoute, type SettingsAreaKind } from './settingsAreas';

/** The settings area the current page is in (GU-166, design §2), from the deepest route match; null outside one. */
export function useSettingsArea(): SettingsAreaKind | null {
  return useRouterState({
    select: (state) => {
      const deepest = state.matches[state.matches.length - 1];
      return deepest ? areaForRoute(deepest.routeId) : null;
    },
  });
}
