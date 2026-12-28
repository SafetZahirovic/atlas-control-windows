// Runs in Vesktop before Discord's own scripts. Atlas signs in by QR code, so Discord's
// automatic conditional-passkey prompt is not needed and would open Windows' "Choose a passkey" dialog.
(() => {
    const marker = "__atlasPasskeyGuard";
    if (window[marker]) return;
    window[marker] = true;
    const conditional = options => options?.mediation === "conditional";
    if (navigator.credentials && typeof navigator.credentials.get === "function") {
        const original = navigator.credentials.get.bind(navigator.credentials);
        navigator.credentials.get = function (options) {
            if (conditional(options))
                return Promise.reject(new DOMException("Conditional passkeys are off in Atlas", "AbortError"));
            return original(options);
        };
    }
    const pkc = window.PublicKeyCredential;
    if (pkc) {
        try {
            if (typeof pkc.isConditionalMediationAvailable === "function")
                pkc.isConditionalMediationAvailable = async () => false;
            if (typeof pkc.getClientCapabilities === "function") {
                const original = pkc.getClientCapabilities.bind(pkc);
                pkc.getClientCapabilities = async () => {
                    const capabilities = await original();
                    return capabilities ? { ...capabilities, conditionalGet: false, conditionalCreate: false } : capabilities;
                };
            }
        } catch {}
    }
})();
