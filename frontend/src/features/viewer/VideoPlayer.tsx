import { useEffect, useRef, useState } from "react";
import { Button, CircularProgress, Typography } from "@mui/material";
import Plyr from "plyr";
import sprite from "gallery-player-sprite?url";
import "plyr/dist/plyr.css";
import { mediaUrl, type MediaItem } from "../catalog/types";
const VideoPlayer = ({
  item,
  navigate,
}: {
  item: MediaItem;
  navigate: (by: number) => void;
}) => {
  const mount = useRef<HTMLDivElement>(null),
    [attempt, setAttempt] = useState(0),
    [phase, setPhase] = useState("loading");
  const navigateRef = useRef(navigate);
  navigateRef.current = navigate;
  useEffect(() => {
    const host = mount.current;
    if (!host) return;
    const v = document.createElement("video");
    v.playsInline = true;
    v.controls = true;
    v.preload = "metadata";
    v.poster = mediaUrl(item, "thumb");
    host.append(v);
    const player = new Plyr(v, {
      controls: [
        "play-large",
        "play",
        "rewind",
        "fast-forward",
        "progress",
        "current-time",
        "mute",
        "volume",
        "settings",
        "fullscreen",
      ],
      settings: ["speed"],
      seekTime: 10,
      clickToPlay: false,
      keyboard: { focused: true, global: false },
      iconUrl: sprite,
      blankVideo: "",
      fullscreen: { enabled: true, iosNative: true },
      storage: { enabled: true, key: "gallery-plyr" },
    });
    let compatible = false,
      playRequested = false,
      alive = true;
    const update = (p: string) => {
      if (alive) setPhase(p);
    };
    const ready = () => update("ready"),
      playing = () => {
        playRequested = true;
        ready();
      },
      loading = () => update("loading");
    const fail = () => {
      if (!alive) return;
      if (compatible) {
        update("failed");
        return;
      }
      compatible = true;
      loading();
      v.src = mediaUrl(item, "compat");
      v.load();
      if (playRequested) void v.play().catch(() => {});
    };
    v.addEventListener("play", () => {
      playRequested = true;
    });
    v.addEventListener("error", fail);
    v.addEventListener("waiting", loading);
    v.addEventListener("playing", playing);
    v.addEventListener("loadedmetadata", ready);
    v.addEventListener("canplay", ready);
    v.addEventListener("pause", ready);
    v.addEventListener("seeking", loading);
    v.addEventListener("seeked", ready);
    let finger: { x: number; y: number; time: number; id: number } | undefined,
      lastTap: { at: number; side: number } | undefined,
      lastTouch = 0;
    const togglePlayback = () => {
      if (v.paused) void v.play().catch(() => {});
      else v.pause();
    };
    const down = (e: PointerEvent) => {
      if (e.pointerType !== "mouse") {
        lastTouch = Date.now();
        if (finger) {
          finger = undefined;
          return;
        }
        finger = {
          x: e.clientX,
          y: e.clientY,
          time: performance.now(),
          id: e.pointerId,
        };
        try {
          v.setPointerCapture(e.pointerId);
        } catch {
          /* The pointer may already be released. */
        }
      }
    };
    const up = (e: PointerEvent) => {
      if (e.pointerType !== "mouse") lastTouch = Date.now();
      if (!finger || finger.id !== e.pointerId) return;
      const start = finger;
      finger = undefined;
      const dx = e.clientX - start.x,
        dy = e.clientY - start.y;
      if (Math.hypot(dx, dy) > 18) {
        lastTap = undefined;
        if (
          Math.abs(dx) > 45 &&
          Math.abs(dx) > Math.abs(dy) * 1.5 &&
          performance.now() - start.time < 1200
        )
          navigateRef.current(dx < 0 ? 1 : -1);
        return;
      }
      player.toggleControls(true);
      const rect = v.getBoundingClientRect(),
        x = (e.clientX - rect.left) / rect.width,
        side = x < 0.35 ? -1 : x > 0.65 ? 1 : 0;
      if (side === 0) {
        lastTap = undefined;
        togglePlayback();
        return;
      }
      if (
        lastTap?.side === side &&
        Date.now() - lastTap.at < 350 &&
        Number.isFinite(v.duration)
      ) {
        v.currentTime = Math.max(
          0,
          Math.min(v.duration, v.currentTime + side * 10),
        );
        lastTap = undefined;
      } else lastTap = { side, at: Date.now() };
    };
    const cancel = () => {
      finger = undefined;
    };
    const click = (event: MouseEvent) => {
      const pointer = event instanceof PointerEvent ? event.pointerType : "";
      if (pointer === "mouse" || (!pointer && Date.now() - lastTouch > 500)) togglePlayback();
    };
    v.addEventListener("pointerdown", down);
    v.addEventListener("pointerup", up);
    v.addEventListener("pointercancel", cancel);
    v.addEventListener("click", click);
    loading();
    v.src = mediaUrl(item, "play");
    return () => {
      alive = false;
      v.removeEventListener("error", fail);
      v.removeEventListener("pointerdown", down);
      v.removeEventListener("pointerup", up);
      v.removeEventListener("pointercancel", cancel);
      v.removeEventListener("click", click);
      player.destroy();
      v.removeAttribute("src");
      v.load();
      host.replaceChildren();
    };
  }, [item.id, item.mtime, attempt]);
  return (
    <div
      className="player"
      onPointerDown={(e) => e.stopPropagation()}
      onPointerUp={(e) => e.stopPropagation()}
      onPointerMove={(e) => e.stopPropagation()}
      onClick={(e) => e.stopPropagation()}
    >
      <div ref={mount} style={{ width: "100%", height: "100%" }} />
      {phase === "loading" && (
        <CircularProgress
          size={30}
          aria-label="Loading video"
          sx={{ position: "absolute", pointerEvents: "none" }}
        />
      )}
      {phase === "failed" && (
        <div className="player-failure">
          <Typography>Could not play this video.</Typography>
          <Button onClick={() => setAttempt(attempt + 1)}>
            Retry playback
          </Button>
        </div>
      )}
    </div>
  );
};
export default VideoPlayer;
