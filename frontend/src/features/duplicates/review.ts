import type { DuplicateGroup } from "../catalog/types";
export interface Review {
  group: number;
  left: string;
  right: string;
  next: number;
}
export const openGroup = (
  groups: DuplicateGroup[],
  index = 0,
): Review | null => {
  const group = groups[index];
  if (!group || group.ids.length < 2) return null;
  return { group: index, left: group.ids[0], right: group.ids[1], next: 2 };
};
export const keepSide = (
  groups: DuplicateGroup[],
  state: Review,
  side: "left" | "right",
): Review | null => {
  const candidate = groups[state.group]?.ids[state.next];
  if (!candidate) return openGroup(groups, state.group + 1);
  return {
    ...state,
    [side === "left" ? "right" : "left"]: candidate,
    next: state.next + 1,
  };
};
