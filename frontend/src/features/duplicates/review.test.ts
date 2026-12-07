import { it, expect } from "vitest";
import { openGroup, keepSide } from "./review";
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
