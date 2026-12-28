// Runs inside Atlas's private Vesktop page. No account tokens leave Discord.
async function atlasDiscord(operation, args) {
    if (operation === "show" || (operation === "qr" && args?.show))
        await window.VesktopNative?.win?.focus?.();
    if (!location.pathname.startsWith("/login") && typeof document !== "undefined")
        document.getElementById("atlas-qr-login")?.remove();
    if (operation === "show") return { ok: true };
    if (operation === "startLogin") {
        await window.VesktopNative?.win?.focus?.();
        setTimeout(() => {
            if (location.href === "https://discord.com/login") location.reload();
            else location.assign("https://discord.com/login");
        }, 100);
        return { ok: true };
    }
    if (operation === "close") {
        await window.VesktopNative?.win?.close?.();
        return { ok: true };
    }
    if (operation === "qr") {
        const onLogin = location.pathname.startsWith("/login");
        let style = document.getElementById("atlas-qr-login");
        const qr = document.querySelector('[class*="qrLogin_"]');
        if (onLogin && qr) {
            for (const button of document.querySelectorAll("button"))
                if (/passkey/i.test(button.textContent || "")) button.dataset.atlasPasskey = "true";
            if (!style) {
                style = document.createElement("style");
                style.id = "atlas-qr-login";
                style.textContent = `
                    button[data-atlas-passkey] { display: none !important; }
                    [class*="qrLogin_"] button { display: none !important; }
                `;
                document.head.append(style);
            }
        } else if (style) style.remove();
        if (onLogin) return { signedIn: false, qrReady: !!qr };
    }
    if (location.pathname.startsWith("/login")) return { signedIn: false };
    const wp = window.Vencord?.Webpack;
    if (!wp) return { error: "Discord is loading. Try Refresh in a moment." };
    function store(name) {
        try { const value = wp.findStore?.(name); if (value) return value; } catch {}
        const value = wp.Common?.[name];
        if (value) return value;
        for (const seed of ["UserStore", "ChannelStore", "GuildStore"]) {
            let ctor = wp.Common?.[seed]?.constructor;
            for (let i = 0; ctor && i < 12; i++, ctor = Object.getPrototypeOf(ctor)) {
                if (typeof ctor.getAll === "function") {
                    const found = [...ctor.getAll()].find(s => s.getName?.() === name);
                    if (found) return found;
                }
            }
        }
        throw new Error("Missing Discord store");
    }
    const user = store("UserStore").getCurrentUser();
    if (!user) return { signedIn: false };
    const channels = store("ChannelStore");
    const selected = store("SelectedChannelStore").getVoiceChannelId();
    const voice = selected ? channels.getChannel(selected) : null;
    if (operation === "status" || operation === "call" || operation === "qr") {
        const media = store("MediaEngineStore");
        const users = store("UserStore");
        let speaking;
        try { speaking = store("SpeakingStore"); } catch {}
        const participants = voice ? Object.values(store("VoiceStateStore").getVoiceStatesForChannel(voice.id) || {}).map(v => {
            const u = users.getUser(v.userId);
            return {
                id: v.userId, name: u?.globalName || u?.username || "Unknown user",
                self: v.userId === user.id, muted: !!(v.mute || v.selfMute),
                deafened: !!(v.deaf || v.selfDeaf), speaking: !!speaking?.isSpeaking?.(v.userId)
            };
        }).sort((a,b) => Number(b.self) - Number(a.self) || a.name.localeCompare(b.name)) : [];
        const result = {
            signedIn: true, name: user.globalName || user.username,
            selfMuted: !!media.isSelfMute(), selfDeafened: !!media.isSelfDeaf(),
            serverMuted: !!media.isServerMute(),
            voice: voice ? { id: voice.id, name: voice.name || "Call", participants } : null
        };
        if (operation === "status") result.guilds = Object.values(store("GuildStore").getGuilds())
            .map(g => ({ id: g.id, name: g.name })).sort((a,b) => a.name.localeCompare(b.name));
        return result;
    }
    if (operation === "logout") {
        const auth = wp.findByProps("logout", "loginToken");
        if (typeof auth?.logout !== "function") return { error: "Discord logout is temporarily unavailable. Try again." };
        await auth.logout();
        return { signedIn: false };
    }
    if (operation === "channels") {
        const groups = store("GuildChannelStore").getChannels(args.id);
        const seen = new Set();
        const result = [];
        for (const group of Object.values(groups)) {
            if (!Array.isArray(group)) continue;
            for (const entry of group) {
                const ch = entry.channel || entry;
                if (!ch.id || seen.has(ch.id) || ![0,2].includes(ch.type)) continue;
                seen.add(ch.id);
                result.push({ id: ch.id, name: ch.name, voice: ch.type === 2 });
            }
        }
        return { channels: result };
    }
    if (operation === "join" || operation === "leave") {
        const ch = operation === "join" ? channels.getChannel(args.id) : null;
        if (operation === "join" && ch?.type !== 2) return { error: "This voice channel is unavailable." };
        wp.Common.FluxDispatcher.dispatch({ type: "VOICE_CHANNEL_SELECT", channelId: ch?.id || null, guildId: ch?.guild_id || null });
        return { ok: true };
    }
    if (operation === "mute" || operation === "deafen") {
        const method = operation === "mute" ? "toggleSelfMute" : "toggleSelfDeaf";
        const actions = wp.findByProps(method);
        if (!actions) return { error: "Discord audio controls are unavailable. Try Refresh." };
        actions[method]();
        return { ok: true };
    }
    if (operation === "dms") return {
        channels: channels.getSortedPrivateChannels().map(ch => ({
            id: ch.id, name: ch.name || ch.recipients.map(id => {
                const u = store("UserStore").getUser(id);
                return u?.globalName || u?.username || "Unknown user";
            }).join(", ")
        }))
    };
    if (operation === "messages") {
        const response = await wp.Common.RestAPI.get({ url: "/channels/" + args.id + "/messages", query: { limit: 20 } });
        return { messages: response.body.reverse().map(m => ({
            name: m.author.global_name || m.author.username,
            text: m.content || (m.attachments?.length ? "[Attachment]" : "[Message]")
        })) };
    }
    if (operation === "send") {
        if (!args.text?.trim() || args.text.length > 512) return { error: "Enter a message of up to 512 characters." };
        await wp.Common.RestAPI.post({ url: "/channels/" + args.id + "/messages", body: { content: args.text, allowed_mentions: { parse: [] } } });
        return { ok: true };
    }
    return { error: "Unknown Discord action." };
}
