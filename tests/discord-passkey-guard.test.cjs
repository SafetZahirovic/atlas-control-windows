const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const source = fs.readFileSync(path.join(__dirname, "..", "src", "App", "DiscordPasskeyGuard.js"), "utf8");

function setup() {
    const calls = [];
    class FakePublicKeyCredential {
        static async isConditionalMediationAvailable() { return true; }
        static async getClientCapabilities() { return { conditionalGet: true, conditionalCreate: true, hybridTransport: true }; }
    }
    const navigator = {
        credentials: {
            async get(options) {
                calls.push(options);
                return { id: "passkey" };
            }
        }
    };
    const window = { PublicKeyCredential: FakePublicKeyCredential };
    const context = vm.createContext({
        window, navigator, PublicKeyCredential: FakePublicKeyCredential, DOMException, Promise
    });
    vm.runInContext(source, context);
    return { window, navigator, FakePublicKeyCredential: FakePublicKeyCredential, calls, context };
}

test("turns off conditional passkey prompts", async () => {
    const app = setup();
    assert.equal(app.window.__atlasPasskeyGuard, true);
    assert.equal(await app.FakePublicKeyCredential.isConditionalMediationAvailable(), false);
    const capabilities = await app.FakePublicKeyCredential.getClientCapabilities();
    assert.equal(capabilities.conditionalGet, false);
    assert.equal(capabilities.conditionalCreate, false);
    assert.equal(capabilities.hybridTransport, true);
    await assert.rejects(
        app.navigator.credentials.get({ mediation: "conditional", publicKey: {} }),
        (error) => error.name === "AbortError"
    );
    assert.equal(app.calls.length, 0);
});

test("keeps explicit passkeys working and installs once", async () => {
    const app = setup();
    vm.runInContext(source, app.context);
    assert.equal(app.window.__atlasPasskeyGuard, true);
    const result = await app.navigator.credentials.get({ publicKey: {} });
    assert.equal(result.id, "passkey");
    assert.equal(app.calls.length, 1);
});
