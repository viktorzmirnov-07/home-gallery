export const startRoute = (storage: Pick<Storage, "getItem">): string => {
  try {
    const previous = storage.getItem("home-gallery-route");
    if (
      previous &&
      /^\/(sections|library|favorites|sfw|nsfw|albums|comics|duplicates|tools|settings)(?:[/?]|$)/.test(
        previous,
      )
    )
      return previous.replace(/^\/sfw(?=\?|$)/, "/library");
    const old = JSON.parse(storage.getItem("home-gallery-view") || "{}");
    const tab =
      (
        {
          all: "library",
          favorites: "favorites",
          sfw: "library",
          nsfw: "nsfw",
          albums: "albums",
          comics: "comics",
          duplicates: "duplicates",
        } as Record<string, string>
      )[old.tab] || "library";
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
    return "/library";
  }
};
