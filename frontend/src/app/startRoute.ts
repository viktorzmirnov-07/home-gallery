export const startRoute = (storage: Pick<Storage, "getItem">): string => {
  try {
    const previous = storage.getItem("home-gallery-route");
    if (
      previous &&
      /^\/(library|favorites|sfw|nsfw|albums|comics|duplicates|tools)(?:[/?]|$)/.test(
        previous,
      )
    )
      return previous;
    const old = JSON.parse(storage.getItem("home-gallery-view") || "{}");
    const tab =
      (
        {
          all: "library",
          favorites: "favorites",
          sfw: "sfw",
          nsfw: "nsfw",
          albums: "albums",
          comics: "comics",
          duplicates: "duplicates",
        } as Record<string, string>
      )[old.tab] || "sfw";
    const path =
      old.album && tab === "albums"
        ? "/albums/" + encodeURIComponent(old.album)
        : "/" + tab;
    const params = new URLSearchParams();
    if (typeof old.query === "string" && old.query) params.set("q", old.query);
    if (Array.isArray(old.tags))
      for (const tag of old.tags)
        if (typeof tag === "string") params.append("tag", tag);
    return path + (params.size ? "?" + params : "");
  } catch {
    return "/sfw";
  }
};
