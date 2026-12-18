document.addEventListener("DOMContentLoaded", () => {
  const statusBox = document.getElementById("statusBox");
  const extIdBox = document.getElementById("extIdBox");
  const copyBtn = document.getElementById("copyBtn");
  const reconnectBtn = document.getElementById("reconnectBtn");

  extIdBox.textContent = chrome.runtime.id;

  function refreshStatus() {
    chrome.runtime.sendMessage({ type: "MCS_GET_BRIDGE_STATUS" }, (res) => {
      if (!res) {
        statusBox.textContent = "Chưa kết nối · Hãy mở ứng dụng & đăng ký Extension ID";
        return;
      }
      const last = res.lastAction ? ` · Lệnh gần nhất: ${res.lastAction}` : "";
      statusBox.textContent = res.connected
        ? `ĐÃ KẾT NỐI CỤC BỘ${last}`
        : "Chờ ứng dụng bật Cầu nối Tab trong mục Cài đặt";
    });
  }

  copyBtn.addEventListener("click", async () => {
    await navigator.clipboard.writeText(chrome.runtime.id);
    copyBtn.textContent = "Đã sao chép!";
    setTimeout(() => { copyBtn.textContent = "Sao chép Extension ID"; }, 1500);
  });

  reconnectBtn.addEventListener("click", () => {
    chrome.runtime.sendMessage({ type: "MCS_RECONNECT_BRIDGE" }, () => refreshStatus());
  });

  refreshStatus();
});
