const say = (key, value) => chrome.i18n.getMessage(key, value);

document.addEventListener("DOMContentLoaded", () => {
  const byId = (id) => document.getElementById(id);
  document.documentElement.lang = chrome.i18n.getUILanguage();
  for (const el of document.querySelectorAll("[data-text]")) el.textContent = say(el.dataset.text);
  byId("extIdBox").textContent = chrome.runtime.id;
  byId("extIdBox").setAttribute("aria-label", say("codeLabel"));

  function refreshStatus() {
    chrome.runtime.sendMessage({ type: "MCS_GET_BRIDGE_STATUS" }, (res) => {
      const on = !chrome.runtime.lastError && res?.connected === true;
      byId("top").classList.toggle("on", on);
      byId("statusBox").textContent = say(on ? "connected" : "notConnected");
      const did = on && res.lastAction ? say(`did${res.lastAction}`) : "";
      byId("last").textContent = did ? say("lastAction", did) : "";
      byId("how").hidden = on;
      byId("reconnectBtn").hidden = on;
    });
  }

  byId("copyBtn").addEventListener("click", async () => {
    await navigator.clipboard.writeText(chrome.runtime.id);
    byId("copyBtn").textContent = say("copied");
    setTimeout(() => { byId("copyBtn").textContent = say("copy"); }, 1500);
  });

  byId("reconnectBtn").addEventListener("click", () => {
    chrome.runtime.sendMessage({ type: "MCS_RECONNECT_BRIDGE" }, () => setTimeout(refreshStatus, 400));
  });

  refreshStatus();
});
