// Motion Control Studio — Zero-Network Local Native Messaging Background Service Worker
const HOST_NAME = "com.motioncontrolstudio.bridge";
const RECONNECT_ALARM = "mcs-reconnect-bridge";
let nativePort = null;
let reconnectTimer = null;
let bridgeConnected = false;
let lastActionName = null;
let reconnectAttempts = 0;
let lastOfflineByHost = false;

function scheduleReconnect(delayMs) {
  const effectiveMs = typeof delayMs === "number"
    ? delayMs
    : Math.min(60000, 4000 * Math.pow(2, Math.min(reconnectAttempts, 4)));
  reconnectAttempts = Math.min(reconnectAttempts + 1, 6);
  if (reconnectTimer) {
    clearTimeout(reconnectTimer);
    reconnectTimer = null;
  }
  // When tray app explicitly reported bridge_offline, rely on longer alarm backoff instead of rapid tight loops.
  if (!lastOfflineByHost) {
    reconnectTimer = setTimeout(() => {
      reconnectTimer = null;
      if (!nativePort) connectBridge();
    }, effectiveMs);
  }
  if (chrome.alarms?.create) {
    try {
      const minutes = lastOfflineByHost ? Math.max(1, effectiveMs / 60000) : Math.max(0.5, effectiveMs / 60000);
      chrome.alarms.create(RECONNECT_ALARM, { delayInMinutes: minutes });
    } catch {
      // Ignore if alarms API unavailable
    }
  }
}

function disconnectExistingPort() {
  if (!nativePort) return;
  const oldPort = nativePort;
  nativePort = null;
  bridgeConnected = false;
  try {
    oldPort.disconnect();
  } catch {
    // Ignore already disconnected port
  }
}

function connectBridge() {
  if (reconnectTimer) {
    clearTimeout(reconnectTimer);
    reconnectTimer = null;
  }
  if (chrome.alarms?.clear) {
    chrome.alarms.clear(RECONNECT_ALARM).catch?.(() => {});
  }
  disconnectExistingPort();

  try {
    const port = chrome.runtime.connectNative(HOST_NAME);
    nativePort = port;
    bridgeConnected = false;
    lastOfflineByHost = false;
    port.onMessage.addListener((msg) => {
      if (nativePort !== port) return;
      void handleHostMessage(msg);
    });
    port.onDisconnect.addListener(() => {
      void chrome.runtime.lastError;
      if (nativePort !== port) return;
      nativePort = null;
      bridgeConnected = false;
      scheduleReconnect();
    });
  } catch {
    nativePort = null;
    bridgeConnected = false;
    scheduleReconnect(10000);
  }
}

async function handleHostMessage(msg) {
  if (!msg || msg.v !== 1) {
    return;
  }
  if (msg.type === "bridge_ready") {
    bridgeConnected = true;
    reconnectAttempts = 0;
    lastOfflineByHost = false;
    return;
  }
  if (msg.type === "bridge_offline") {
    bridgeConnected = false;
    lastOfflineByHost = true;
    return;
  }
  if (msg.type !== "gesture_action" || !msg.action) {
    return;
  }

  bridgeConnected = true;
  reconnectAttempts = 0;
  lastOfflineByHost = false;
  lastActionName = msg.action;
  const tabs = await chrome.tabs.query({});
  if (!tabs || tabs.length === 0) return;

  // Priority: 1) Tab actively emitting audio, 2) Active tab in last focused window
  let targetTab = tabs.find(t => t.audible) || tabs.find(t => t.active);
  if (!targetTab || !targetTab.id) return;

  try {
    await chrome.tabs.sendMessage(targetTab.id, {
      type: "MCS_TAB_ACTION",
      action: msg.action
    });
  } catch {
    // Content script not injected on internal chrome:// pages; ignore safely
  }
}

chrome.runtime.onMessage.addListener((req, _sender, sendResponse) => {
  if (req && req.type === "MCS_GET_BRIDGE_STATUS") {
    if (!nativePort) {
      reconnectAttempts = 0;
      connectBridge();
    }
    sendResponse({
      connected: bridgeConnected,
      extensionId: chrome.runtime.id,
      lastAction: lastActionName
    });
    return true;
  }
  if (req && req.type === "MCS_RECONNECT_BRIDGE") {
    reconnectAttempts = 0;
    connectBridge();
    sendResponse({ connected: bridgeConnected });
    return true;
  }
  return false;
});

if (chrome.alarms?.onAlarm) {
  chrome.alarms.onAlarm.addListener((alarm) => {
    if (alarm.name === RECONNECT_ALARM && !bridgeConnected && !nativePort) {
      connectBridge();
    }
  });
}

chrome.runtime.onInstalled.addListener(connectBridge);
chrome.runtime.onStartup.addListener(connectBridge);
connectBridge();
