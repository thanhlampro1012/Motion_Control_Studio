// Motion Control Studio — Zero-Network Local Native Messaging Background Service Worker
const HOST_NAME = "com.motioncontrolstudio.bridge";
let nativePort = null;
let reconnectTimer = null;
let bridgeConnected = false;
let lastActionName = null;

function connectBridge() {
  if (reconnectTimer) {
    clearTimeout(reconnectTimer);
    reconnectTimer = null;
  }

  try {
    nativePort = chrome.runtime.connectNative(HOST_NAME);
    bridgeConnected = true;
    nativePort.onMessage.addListener(handleHostMessage);
    nativePort.onDisconnect.addListener(() => {
      nativePort = null;
      bridgeConnected = false;
      reconnectTimer = setTimeout(connectBridge, 4000);
    });
  } catch {
    nativePort = null;
    bridgeConnected = false;
    reconnectTimer = setTimeout(connectBridge, 5000);
  }
}

async function handleHostMessage(msg) {
  if (!msg || msg.v !== 1 || msg.type !== "gesture_action" || !msg.action) {
    return;
  }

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
    sendResponse({
      connected: bridgeConnected,
      extensionId: chrome.runtime.id,
      lastAction: lastActionName
    });
    return true;
  }
  if (req && req.type === "MCS_RECONNECT_BRIDGE") {
    connectBridge();
    sendResponse({ connected: bridgeConnected });
    return true;
  }
  return false;
});

chrome.runtime.onInstalled.addListener(connectBridge);
chrome.runtime.onStartup.addListener(connectBridge);
connectBridge();
