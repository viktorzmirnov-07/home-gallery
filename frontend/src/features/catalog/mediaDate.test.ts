import { describe, expect, it } from "vitest";
import { createMediaDateFormatter } from "./mediaDate";
import type { MediaDate } from "./types";

const format = createMediaDateFormatter("en-GB", "Europe/Kyiv");
const display = (source: MediaDate["source"], value: string) => format({ mediaDate: { source, value }, mtime: 0 });

describe("Gallery calendar dates", () => {
  it("uses the camera's recorded day when the viewer is in another timezone", () => {
    const date = display("photo-metadata", "2020-06-01T00:15:27+09:00");
    expect(date?.day).toBe("1 Jun 2020");
    expect(date?.detail).toContain("00:15:27 UTC+09:00");
  });
  it("shows camera wall times and filename-only dates without inventing a timezone or clock", () => {
    expect(display("photo-metadata", "2020-06-01T00:15:27")?.detail).toBe("1 Jun 2020 · 00:15:27");
    const date = display("filename", "2020-06-01");
    expect(date?.detail).toBe(date?.day);
    expect(date?.day).toBe("1 Jun 2020");
  });
  it("shows a UTC video instant in the viewer's timezone and preserves explicit camera offsets", () => {
    const date = display("video-metadata", "2020-01-01T22:30:00Z");
    expect(date?.day).toBe("2 Jan 2020");
    expect(date?.detail).toContain("00:30:00");
    expect(display("video-metadata", "2020-01-01T22:30:00+00:00")?.day).toBe("1 Jan 2020");
  });
  it("labels file dates and converts a legacy nanosecond mtime to the same local date", () => {
    const date = display("modified", "2020-01-01T22:30:00Z");
    const mtime = Date.parse("2020-01-01T22:30:00Z") * 1_000_000;
    expect(format({ mtime })).toMatchObject({ day: "2 Jan 2020", detail: date?.detail, label: "File modified" });
  });
});
