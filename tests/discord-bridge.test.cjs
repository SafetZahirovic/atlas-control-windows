const { test } = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");
const script = fs.readFileSync("src/App/DiscordBridge.js", "utf8");
function setup(path = "/channels/@me") {
    const events = [], posts = [], focusCalls = [], closeCalls = [], nav = [], timers = [];
    const location = {
        pathname: path, href: "https://discord.com" + path,
        assign(url) { nav.push({assign: url}); this.href = url; },
        reload() { nav.push({reload: true}); }
    };
    let selected = null, muted = false, deafened = false, loggedOut = false;
    const channels = { "123": { id: "123", guild_id: "42", name: "Voice", type: 2 } };
    const stores = {
        UserStore: { getCurrentUser: () => loggedOut ? null : ({ id:"me", username: "Tester" }), getUser: id => ({username:id}) },
        MediaEngineStore: { isSelfMute: () => muted, isSelfDeaf: () => deafened, isServerMute: () => false },
        VoiceStateStore: { getVoiceStatesForChannel: () => ({ me:{userId:"me",selfMute:muted}, friend:{userId:"friend",selfMute:true} }) },
        SpeakingStore: { isSpeaking: id => id === "me" && !muted },
        ChannelStore: { getChannel: id => channels[id], getSortedPrivateChannels: () => [{id:"456",name:"Group",recipients:[]}] },
        SelectedChannelStore: { getVoiceChannelId: () => selected },
        GuildStore: { getGuilds: () => ({ "42": { id: "42", name: "Server" } }) },
        GuildChannelStore: { getChannels: () => ({ VOCAL: [{ channel: channels["123"] }], duplicate: [{channel: channels["123"]}] }) }
    };
    const context = vm.createContext({
        location,
        setTimeout: fn => { timers.push(fn); return timers.length; },
        document: { getElementById: () => null, querySelector: () => null },
        window: {
            VesktopNative: { win: {
                focus: async () => { focusCalls.push(true); },
                close: async () => { closeCalls.push(true); }
            } },
            Vencord: { Webpack: {
                findStore: name => stores[name],
                findByProps: name => name === "logout" ? {logout:async()=>{loggedOut=true}} :
                    name === "toggleSelfMute" ? {toggleSelfMute:()=>{muted=!muted}} : {toggleSelfDeaf:()=>{deafened=!deafened}},
                Common: {
                    FluxDispatcher: { dispatch: event => { events.push(event); selected=event.channelId; } },
                    RestAPI: { post: async request => posts.push(request) }
                }
            }}
        }
    });
    vm.runInContext(script, context);
    return {
        call: (operation, args) => context.atlasDiscord(operation, args), events, posts, focusCalls, closeCalls, nav,
        runTimers: () => { while (timers.length) timers.shift()(); }
    };
}
test("login page needs no initialized stores", async () => {
    const client = setup("/login");
    assert.equal((await client.call("status")).signedIn, false);
});
test("lists guilds and deduplicates channels", async () => {
    const client = setup();
    assert.equal((await client.call("status")).guilds[0].name, "Server");
    assert.equal((await client.call("channels", {id:"42"})).channels.length, 1);
});
test("joining and leaving dispatch only explicit actions", async () => {
    const client = setup();
    await client.call("status");
    assert.equal(client.events.length, 0);
    await client.call("join", {id:"123"});
    assert.equal(client.events[0].channelId, "123");
    await client.call("leave");
    assert.equal(client.events[1].channelId, null);
    assert.ok((await client.call("join", {id:"missing"})).error);
    assert.equal(client.events.length, 2);
});
test("message length is checked and mentions do not ping", async () => {
    const client = setup();
    assert.ok((await client.call("send", {id:"123",text:" "})).error);
    assert.equal(client.posts.length, 0);
    await client.call("send", {id:"123",text:"Hello"});
    assert.equal(client.posts[0].body.content, "Hello");
    assert.equal(client.posts[0].body.allowed_mentions.parse.length, 0);
});

test("reads conversations through the supported sorted-channel API", async () => {
    const client = setup();
    const result = await client.call("dms");
    assert.equal(result.channels[0].name, "Group");
});

test("call state includes participants and reflects microphone changes", async () => {
    const client = setup();
    await client.call("join", {id:"123"});
    let result = await client.call("call");
    assert.equal(result.voice.participants.length, 2);
    assert.equal(result.voice.participants[0].self, true);
    assert.equal(result.voice.participants[0].speaking, true);
    assert.equal(result.voice.participants[1].muted, true);
    await client.call("mute");
    result = await client.call("call");
    assert.equal(result.selfMuted, true);
    assert.equal(result.voice.participants[0].muted, true);
    await client.call("deafen");
    assert.equal((await client.call("call")).selfDeafened, true);
});
test("logout ends the signed-in view only on an explicit action", async () => {
    const client = setup();
    assert.equal((await client.call("status")).signedIn, true);
    await client.call("logout");
    assert.equal((await client.call("status")).signedIn, false);
});

test("startLogin shows Vesktop and reloads a fresh login page", async () => {
    const login = setup("/login?redirect_to=%2Fchannels%2F%40me");
    assert.equal((await login.call("startLogin")).ok, true);
    assert.equal(login.focusCalls.length, 1);
    assert.equal(login.nav.length, 0);
    login.runTimers();
    assert.equal(login.nav[0].assign, "https://discord.com/login");
    const exact = setup("/login");
    await exact.call("startLogin");
    exact.runTimers();
    assert.equal(exact.nav[0].reload, true);
});

test("qr asks Vesktop to show its window once and reports a finished login", async () => {
    const login = setup("/login");
    assert.equal((await login.call("qr")).signedIn, false);
    assert.equal(login.focusCalls.length, 0);
    assert.equal((await login.call("show")).ok, true);
    assert.equal(login.focusCalls.length, 1);
    await login.call("qr", {show: true});
    assert.equal(login.focusCalls.length, 2);
    await login.call("qr");
    assert.equal(login.focusCalls.length, 2);
    const signedIn = setup();
    assert.equal((await signedIn.call("qr")).signedIn, true);
    assert.equal(signedIn.focusCalls.length, 0);
    assert.equal((await signedIn.call("show")).ok, true);
    assert.equal(signedIn.focusCalls.length, 1);
    assert.equal((await signedIn.call("close")).ok, true);
    assert.equal(signedIn.closeCalls.length, 1);
});
