import type { AreaDto } from '../../api/areas';

/** The separator of an area's path ("Backend › Payments"). */
export const AREA_PATH_SEPARATOR = ' › ';

/** An area as the tree shows it: how deep it is (0 at the top) and its path from the top. */
export interface AreaRow {
  area: AreaDto;
  depth: number;
  path: string;
}

/**
 * The areas as rows, in the API's order (parents before their children), with each one's depth and path. An area
 * whose parent is missing (never expected) is treated as a top area.
 */
export function areaRows(areas: readonly AreaDto[]): AreaRow[] {
  const byId = new Map(areas.map((area) => [area.id, area]));
  return areas.map((area) => {
    const names: string[] = [];
    const seen = new Set<string>();
    for (let current: AreaDto | undefined = area; current && !seen.has(current.id); current = current.parentId ? byId.get(current.parentId) : undefined) {
      seen.add(current.id);
      names.unshift(current.name);
    }
    return { area, depth: names.length - 1, path: names.join(AREA_PATH_SEPARATOR) };
  });
}

/** The path of the area with `id` ("Backend › Payments"), or null when it is not among them. */
export function areaPath(areas: readonly AreaDto[], id: string | null | undefined): string | null {
  if (!id) {
    return null;
  }
  return areaRows(areas).find((row) => row.area.id === id)?.path ?? null;
}

/** The ids of the area and every area inside it. */
export function subtreeIds(areas: readonly AreaDto[], id: string): Set<string> {
  const ids = new Set([id]);
  let grew = true;
  while (grew) {
    grew = false;
    for (const area of areas) {
      if (area.parentId && ids.has(area.parentId) && !ids.has(area.id)) {
        ids.add(area.id);
        grew = true;
      }
    }
  }
  return ids;
}

/** Where the area can move: any area of the project but itself and those inside it (the top is offered apart). */
export function moveTargets(areas: readonly AreaDto[], id: string): AreaRow[] {
  const inside = subtreeIds(areas, id);
  return areaRows(areas).filter((row) => !inside.has(row.area.id));
}

/**
 * The areas the issue form offers (GU-40): those where the person may create issues, plus the issue's own area so it
 * stays shown when they may not.
 */
export function pickableAreas(areas: readonly AreaDto[], currentId: string | null): AreaRow[] {
  return areaRows(areas).filter((row) => row.area.mayAddIssues || row.area.id === currentId);
}
