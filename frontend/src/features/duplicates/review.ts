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

export interface ReviewSession {
  groups: DuplicateGroup[];
  review: Review | null;
  recovery: { token: string; previous: Review } | null;
}

export const startReview = (
  available: DuplicateGroup[],
  target: string,
): ReviewSession => {
  let groups = available;
  if (target !== "all") {
    const matchingGroup = available.find((group) => group.ids.includes(target));
    groups = matchingGroup ? [matchingGroup] : [];
  }
  return { groups, review: openGroup(groups), recovery: null };
};

// Keep the active comparison and its undo token within this browser tab.
const storageKey = "home-gallery-duplicate-review";
export const restoreReview = (
  entry: string,
  available: DuplicateGroup[],
  target: string,
): ReviewSession => {
  try {
    const saved = JSON.parse(sessionStorage.getItem(storageKey) || "null");
    if (saved?.entry === entry && saved.target === target && Array.isArray(saved.session?.groups)) {
      return saved.session;
    }
  } catch {
    // Storage can be unavailable in a private browsing context.
  }
  return startReview(available, target);
};

export const saveReview = (
  entry: string,
  target: string,
  session: ReviewSession,
) => {
  try {
    sessionStorage.setItem(storageKey, JSON.stringify({ entry, target, session }));
  } catch {
    // The in-memory review stays usable if the snapshot exceeds the tab's storage quota.
  }
};
