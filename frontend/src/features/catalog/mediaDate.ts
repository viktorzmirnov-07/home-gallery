import type { MediaItem } from "./types";

const sourceLabels = {
  "photo-metadata": "Date taken (photo metadata)",
  "video-metadata": "Date recorded (video metadata)",
  filename: "Date from filename",
  modified: "File modified",
};

export const createMediaDateFormatter = (locale?: string, timeZone?: string) => {
  const day = new Intl.DateTimeFormat(locale, { dateStyle: "medium", timeZone });
  const moment = new Intl.DateTimeFormat(locale, { dateStyle: "medium", timeStyle: "long", timeZone });
  const cameraDay = new Intl.DateTimeFormat(locale, { dateStyle: "medium", timeZone: "UTC" });
  const cameraClock = new Intl.DateTimeFormat(locale, { timeStyle: "medium", timeZone: "UTC" });

  return ({ mediaDate, mtime }: Pick<MediaItem, "mediaDate" | "mtime">) => {
    if (mediaDate) {
      const { source, value } = mediaDate;
      const label = sourceLabels[source];
      // Container UTC timestamps and filesystem times are instants. Camera offsets and
      // filenames instead describe the original local calendar day and clock.
      if (source === "modified" || (source === "video-metadata" && value.endsWith("Z"))) {
        const instant = new Date(value);
        if (Number.isFinite(instant.getTime())) {
          return { value, label, day: day.format(instant), detail: moment.format(instant) };
        }
      } else {
        const zone = value.match(/(Z|[+-]\d{2}:\d{2})$/)?.[0] ?? "";
        const clock = zone ? value.slice(0, -zone.length) : value;
        const hasTime = clock.includes("T");
        const wall = new Date(hasTime ? clock + "Z" : clock + "T00:00:00Z");
        if (Number.isFinite(wall.getTime())) {
          const recordedDay = cameraDay.format(wall);
          const zoneLabel = zone === "Z" || zone === "+00:00" ? " UTC" : zone ? " UTC" + zone : "";
          const detail = hasTime ? recordedDay + " · " + cameraClock.format(wall) + zoneLabel : recordedDay;
          return { value, label, day: recordedDay, detail };
        }
      }
    }
    const modified = new Date(Math.trunc(mtime / 1_000_000));
    if (!Number.isFinite(modified.getTime())) return null;
    return {
      value: modified.toISOString(), label: sourceLabels.modified,
      day: day.format(modified), detail: moment.format(modified),
    };
  };
};

export const describeMediaDate = createMediaDateFormatter();
