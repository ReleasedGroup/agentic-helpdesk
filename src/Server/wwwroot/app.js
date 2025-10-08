window.helpdesk = window.helpdesk || {};

// Registers paste handler on a DOM element by id. Invokes .NET method with base64 data
window.helpdesk.registerPaste = function (elementId, dotnetRef) {
  const el = document.getElementById(elementId);
  if (!el) return;
  el.addEventListener('paste', async (e) => {
    try {
      const items = e.clipboardData?.items || [];
      for (let i = 0; i < items.length; i++) {
        const it = items[i];
        if (it.kind === 'file') {
          const file = it.getAsFile();
          if (!file) continue;
          const arr = await file.arrayBuffer();
          const b64 = base64FromArrayBuffer(arr);
          await dotnetRef.invokeMethodAsync('AddPastedFile', file.name || 'pasted-image', file.type || 'application/octet-stream', b64);
        }
      }
    } catch { /* no-op */ }
  });
};

function base64FromArrayBuffer(arrayBuffer) {
  const bytes = new Uint8Array(arrayBuffer);
  let binary = '';
  const chunk = 0x8000;
  for (let i = 0; i < bytes.length; i += chunk) {
    const sub = bytes.subarray(i, i + chunk);
    binary += String.fromCharCode.apply(null, sub);
  }
  return btoa(binary);
}

