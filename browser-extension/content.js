// Motion Control Studio — Privacy-Safe Local HTML5 Media & Web Slide Controller (0 Network / 0 URL Logging)
(() => {
  function findPrimaryMedia() {
    const mediaList = Array.from(document.querySelectorAll("video, audio"));
    if (mediaList.length === 0) return null;
    return mediaList.find(m => !m.paused && !m.ended) || mediaList[0];
  }

  function dispatchSlideKey(keyName, keyCode) {
    const evInit = { key: keyName, code: keyName, keyCode, which: keyCode, bubbles: true, cancelable: true };
    const target = document.activeElement || document.body;
    target.dispatchEvent(new KeyboardEvent("keydown", evInit));
    target.dispatchEvent(new KeyboardEvent("keyup", evInit));
  }

  chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
    if (!msg || msg.type !== "MCS_TAB_ACTION") return false;

    const media = findPrimaryMedia();
    switch (msg.action) {
      case "MediaPlayPause":
        if (media) {
          if (media.paused) Promise.resolve(media.play()).catch(() => {});
          else media.pause();
          sendResponse({ handled: true });
          return true;
        }
        break;

      case "MediaNext":
        if (media) {
          media.currentTime = Math.min(media.duration || Infinity, media.currentTime + 10);
          sendResponse({ handled: true });
          return true;
        }
        break;

      case "MediaPrevious":
        if (media) {
          media.currentTime = Math.max(0, media.currentTime - 10);
          sendResponse({ handled: true });
          return true;
        }
        break;

      case "VolumeUp":
        if (media) {
          media.volume = Math.min(1.0, media.volume + 0.08);
          sendResponse({ handled: true });
          return true;
        }
        break;

      case "VolumeDown":
        if (media) {
          media.volume = Math.max(0.0, media.volume - 0.08);
          sendResponse({ handled: true });
          return true;
        }
        break;

      case "SlideNext":
        dispatchSlideKey("ArrowRight", 39);
        sendResponse({ handled: true });
        return true;

      case "SlidePrevious":
        dispatchSlideKey("ArrowLeft", 37);
        sendResponse({ handled: true });
        return true;

      case "ScrollDown":
      case "ScrollUp": {
        const dy = msg.action === "ScrollDown" ? 320 : -320;
        const scroller = document.scrollingElement || document.documentElement || document.body;
        if (scroller) {
          scroller.scrollBy({ top: dy, behavior: "smooth" });
          sendResponse({ handled: true });
          return true;
        }
        break;
      }
    }

    sendResponse({ handled: false });
    return true;
  });
})();
