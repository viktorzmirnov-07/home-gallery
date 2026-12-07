import { it, expect, vi } from "vitest";
import { openGroup, keepSide, startReview, restoreReview, saveReview } from "./review";
const groups = [
  { ids: ["a", "b", "c"], type: "exact", match: 100 },
  { ids: ["x", "y"], type: "visual", match: 97 },
];
it("keeps the winner on its original side and advances across groups", () => {
  const initial = openGroup(groups)!;
  const second = keepSide(groups, initial, "right")!;
  expect([second.left, second.right]).toEqual(["c", "b"]);
  const third = keepSide(groups, second, "left")!;
  expect([third.left, third.right]).toEqual(["x", "y"]);
  expect(keepSide(groups, third, "left")).toBeNull();
  expect([initial.left, initial.right]).toEqual(["a", "b"]);
});
it("opens a group by file ID after a rescan changes group order", () => {
  expect(startReview([...groups].reverse(), "a").groups).toEqual([groups[0]]);
  expect(startReview(groups, "missing").review).toBeNull();
  expect(startReview(groups, "all").groups).toEqual(groups);
});
it("restores a review entry and its undo action after current matches have changed", () => {
  const storage = new Map<string, string>();
  vi.stubGlobal("sessionStorage", {
    getItem: (key: string) => storage.get(key) ?? null,
    setItem: (key: string, value: string) => storage.set(key, value),
  });
  try {
    const session = startReview(groups, "a");
    const previous = session.review!;
    const updated = {
      ...session,
      review: keepSide(session.groups, previous, "right"),
      recovery: { token: "example", previous },
    };
    saveReview("opened-entry", "a", updated);
    expect(restoreReview("opened-entry", [], "a")).toEqual(updated);
    expect(restoreReview("new-entry", [], "a").recovery).toBeNull();
    expect(restoreReview("opened-entry", groups, "all").groups).toEqual(groups);
  } finally {
    vi.unstubAllGlobals();
  }
});
