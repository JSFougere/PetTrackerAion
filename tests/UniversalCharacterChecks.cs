using System.Text;
using System.Text.Json;
using PetTracker;

static class UniversalCharacterChecks
{
    // Every identity and account in this file is generated synthetic test data.
    static byte[] Var(int value)
    {
        var bytes = new List<byte>();
        do { bytes.Add((byte)((value & 127) | (value > 127 ? 128 : 0))); value >>= 7; } while (value > 0);
        return bytes.ToArray();
    }

    static byte[] Body(int entity, string name, int server, byte marker = 7)
    {
        var utf8 = Encoding.UTF8.GetBytes(name);
        return Var(entity).Concat(new byte[4]).Concat(new[] { marker, (byte)utf8.Length })
            .Concat(utf8).Concat(BitConverter.GetBytes((ushort)server)).ToArray();
    }

    static byte[] Frame(byte op, byte family, byte[] body) => Var(body.Length + 6).Concat(new[] { op, family }).Concat(body).ToArray();
    static byte[] Identity(int entity, string name, int server) => Frame(0x33, 0x36, Body(entity, name, server));
    static byte[] Snapshot(int total)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(0); writer.Write((byte)1); writer.Write(1007); writer.Write(1007); writer.Write(1);
        writer.Write((byte)1); writer.Write(1007); writer.Write(total);
        return Frame(0, 0x90, buffer.ToArray());
    }
    static byte[] Reward() => Frame(0x0d, 0x90, new byte[] { 1 }.Concat(BitConverter.GetBytes(1007)).Concat(BitConverter.GetBytes(1)).ToArray());

    public static void Run(Action<bool, string> check, string root)
    {
        foreach (int entity in new[] { 1, 99, 100, 999999, 1000000, int.MaxValue })
        foreach (byte marker in new byte[] { 7, 55, 63 })
        foreach (string name in new[] { "SyntheticHero", "Test7", "Test-Hero", "Test_Hero", "Test'Hero", "Épreuve", "가상영웅", "Тест", new string('A', 30) })
        {
            var local = GameProtocol.Local(0x33, 0x36, Body(entity, name, 42000, marker), out string result);
            check(local == new LocalCharacter(entity, name, 42000) && result == "Decoded identity", "Positive identity range, supported markers and UTF-8 names decode independently of saved data");
        }
        var valid = Body(1, "SyntheticHero", 42000);
        for (int length = 0; length < valid.Length; length++)
            check(GameProtocol.Local(0x33, 0x36, valid.AsSpan(0, length)) == null, "Every truncated required identity field is rejected without throwing");
        foreach (string name in new[] { "", new string('A', 31), "1234", "Test Hero", "Test\nHero", "Test/Hero" })
            check(GameProtocol.Local(0x33, 0x36, Body(1, name, 42000)) == null, "Malformed identity names remain rejected");
        check(GameProtocol.Local(0x33, 0x36, Body(0, "SyntheticHero", 42000)) == null, "Zero entity remains invalid");
        var badUtf8 = Body(1, "AB", 42000); badUtf8[7] = 0xff;
        check(GameProtocol.Local(0x33, 0x36, badUtf8) == null, "Invalid UTF-8 remains rejected");
        check(GameProtocol.Local(0x33, 0x36, Body(1, "SyntheticHero", 42000, 99), out string unsupported) == null && unsupported == "Unsupported identity marker", "Unknown protocol markers are diagnosed, never guessed");
        check(GameProtocol.Local(0x34, 0x36, valid) == null && GameProtocol.Local(0x33, 0x37, valid) == null, "Other message lanes cannot impersonate a local identity");

        foreach (bool snapshotFirst in new[] { true, false })
        foreach (int entity in new[] { 1, 1000000, int.MaxValue })
        {
            string folder = Path.Combine(root, "synthetic-clean-" + snapshotFirst + "-" + entity);
            string key;
            using (var fresh = new Engine(folder))
            {
                if (snapshotFirst) fresh.Feed("login", Snapshot(8));
                var identity = Identity(entity, "SyntheticNewHero", 42000);
                foreach (byte value in identity) fresh.Feed("login", new[] { value });
                if (!snapshotFirst) fresh.Feed("login", Snapshot(8));
                key = fresh.Book.SelectedProfileKey!;
                check(fresh.Tracker.Ready && fresh.Book.Profiles.Count == 1 && fresh.Tracker.LocalEntity == entity && fresh.Tracker.Profile.Pets[1007].CurrentSouls == 8, "A different clean data directory detects fragmented identity and either login order without cache");
                fresh.Feed("login", identity);
                check(fresh.Book.SelectedProfileKey == key && fresh.Book.Profiles.Count == 1, "Repeated identities do not create duplicate profiles");
            }
            using var reopened = new Engine(folder);
            check(!reopened.Tracker.Ready, "A saved collection cannot fabricate live character detection");
            reopened.Feed("reconnect", Identity(entity, "SyntheticNewHero", 42000));
            check(reopened.Tracker.Ready && reopened.Book.SelectedProfileKey == key, "Verified character/server binding survives restart");
        }

        string accountsRoot = Path.Combine(root, "synthetic-account-separation");
        using (var engine = new Engine(accountsRoot))
        {
            engine.Feed("first", Identity(1, "SyntheticSameName", 42000));
            engine.Feed("first", Snapshot(8));
            string first = engine.Book.SelectedProfileKey!;
            long? firstObservation = engine.View(true, 1, 0, 0, 0, true).DetectedIdentitySequence;
            engine.Execute(new("patch", Patch: SettingsPatch.Fields((nameof(AppSettings.ShareAllCharacters), true))));
            engine.Feed("other-server", Identity(1000000, "SyntheticSameName", 42001));
            engine.Feed("other-server", Snapshot(19));
            bool sameNameStale = false;
            try { engine.Execute(new("link", Name: "SyntheticSameName", IdentitySequence: firstObservation)); }
            catch (InvalidOperationException) { sameNameStale = true; }
            check(sameNameStale, "A same-name server change invalidates a link request captured before that observation");
            engine.Feed("first", Reward());
            check(!engine.Tracker.Ready && engine.View(true, 1, 0, 0, 0, true).DetectedCharacter == "SyntheticSameName" && engine.View(true, 1, 0, 0, 0, true).Profile.Pets[1007].CurrentSouls == 8, "Same-name other-server login is detected but cannot modify the old account, including late old-flow rewards");
            engine.Execute(new("create", Name: "SyntheticSameName", AccountName: "Synthetic second account"));
            string second = engine.Book.SelectedProfileKey!;
            check(second != first && engine.Tracker.Ready && engine.Tracker.Profile.Pets[1007].CurrentSouls == 19, "A separate account receives only the new flow's collection");
            engine.Feed("first-reconnect", Identity(2, "SyntheticSameName", 42000));
            engine.Feed("first-reconnect", Snapshot(9));
            check(engine.Book.SelectedProfileKey == first && engine.Tracker.Ready && engine.Tracker.Profile.Pets[1007].CurrentSouls == 9, "Known character/server pair automatically selects its own account despite transient entity changes");
            bool refused = false;
            try { engine.Execute(new("link", Name: "SyntheticSameName", Key: second, IdentitySequence: engine.View(true, 1, 0, 0, 0, true).DetectedIdentitySequence)); }
            catch (InvalidOperationException) { refused = true; }
            check(refused && engine.Book.SelectedProfileKey == first, "Explicit linking cannot steal a verified character from another account");
            engine.Feed("unknown", Identity(3, "SyntheticUnknown", 42000));
            engine.Feed("unknown", Snapshot(12));
            check(!engine.Tracker.Ready && !engine.Book.Selected!.Matches("SyntheticUnknown"), "Unknown character stays unlinked even with the legacy sharing preference enabled");
            engine.Execute(new("link", Name: "SyntheticUnknown", IdentitySequence: engine.View(true, 1, 0, 0, 0, true).DetectedIdentitySequence));
            check(engine.Tracker.Ready && engine.Tracker.Profile.Pets[1007].CurrentSouls == 12, "Explicit same-account membership imports the detected flow's baseline");
            engine.Gap("unknown", true); engine.RetireFlow("unknown");
            bool stale = false;
            try { engine.Execute(new("link", Name: "SyntheticSameName", IdentitySequence: engine.View(true, 1, 0, 0, 0, true).DetectedIdentitySequence)); }
            catch (InvalidOperationException) { stale = true; }
            check(stale && engine.View(true, 1, 0, 0, 0, true).DetectedCharacter == null, "Retiring the newest identity cannot revive an older detected character or stale link request");
            engine.Feed("fresh", Identity(4, "SyntheticUnknown", 42000));
            engine.Feed("fresh", Snapshot(13));
            engine.Feed("fresh", Frame(0x33, 0x36, Body(5, "SyntheticUnparsed", 42000, 99)));
            engine.Feed("fresh", Reward());
            var view = engine.View(true, 1, 0, 0, 0, true);
            check(!view.Ready && view.DetectedCharacter == null && view.Profile.Pets[1007].CurrentSouls == 13, "Unsupported new identity pauses the previous character instead of writing to its collection");
            check(view.Health!.Identity is { UnsupportedMarker: 1, BindingRejected: > 0 }, "Typed diagnostics distinguish format rejection from profile binding rejection");
            engine.WriteHealth(true, 1, 20, 0, 0, true);
            string health = File.ReadAllText(Path.Combine(accountsRoot, "connection-status.json"));
            check(!health.Contains("Synthetic") && !health.Contains(first) && !health.Contains(second) && !health.Contains("42000"), "Persistent health contains no synthetic identity values or profile keys");
        }

        var wire = new CollectionWire(Catalog.Entries.Select(p => p.Id));
        DecodeFault? fault = null; wire.Faulted += f => fault = f;
        wire.Feed(Frame(0, 0x90, Encoding.UTF8.GetBytes("SYNTHETIC_PRIVATE_TEXT")));
        check(fault != null && fault.Prefix.Length == 0, "Malformed collection diagnostics retain no opaque body bytes");
        var activity = new ProtocolActivity(); var now = DateTimeOffset.UtcNow; activity.Start(now);
        activity.Observe(0x41, 0x36, Encoding.UTF8.GetBytes("SYNTHETIC_PRIVATE_TEXT"), "Non-pet or unsupported NPC layout", now);
        check(activity.View().Samples.Single().Prefix.Length == 0, "Activity checks do not retain opaque appearance bytes");

        using (var sameStream = new Engine(Path.Combine(root, "synthetic-cross-account-same-stream")))
        {
            sameStream.Feed("one-stream", Identity(1, "SyntheticOldOwner", 42000));
            sameStream.Feed("one-stream", Snapshot(8));
            string oldKey = sameStream.Book.SelectedProfileKey!;
            sameStream.Feed("one-stream", Snapshot(19));
            check(sameStream.Tracker.Profile.Pets[1007].CurrentSouls == 8 && !sameStream.View(true, 1, 0, 0, 0, true).CollectionSynced, "A replacement login snapshot waits for identity before overwriting the old account");
            long? previous = sameStream.View(true, 1, 0, 0, 0, true).DetectedIdentitySequence;
            sameStream.Feed("one-stream", Identity(2, "SyntheticNewOwner", 42001));
            check(!sameStream.Tracker.Ready && sameStream.View(true, 1, 0, 0, 0, true).Profile.Pets[1007].CurrentSouls == 8, "Snapshot-before-unknown-identity on the same stream preserves the previous collection");
            bool staleRequest = false;
            try { sameStream.Execute(new("link", Name: "SyntheticNewOwner", IdentitySequence: previous)); }
            catch (InvalidOperationException) { staleRequest = true; }
            check(staleRequest, "A stale observation cannot authorize a different character link");
            sameStream.Execute(new("create", Name: "SyntheticNewOwner", AccountName: "Synthetic separate owner"));
            check(sameStream.Tracker.Ready && sameStream.Tracker.Profile.Pets[1007].CurrentSouls == 19 && sameStream.Book.SelectedProfileKey != oldKey, "The deferred baseline is imported only into its newly identified account");
            var old = JsonSerializer.Deserialize<Profile>(File.ReadAllText(Path.Combine(root, "synthetic-cross-account-same-stream", "profiles", oldKey + ".json")))!;
            check(old.Pets[1007].CurrentSouls == 8, "Disk evidence preserves the previous account's original balance");
        }

        foreach (bool reuseFlow in new[] { true, false })
        using (var pendingLink = new Engine(Path.Combine(root, "synthetic-unlinked-flow-pressure-" + reuseFlow)))
        {
            string awaitingFlow = reuseFlow ? "primary" : "unlinked";
            string? protectedFlow = null;
            pendingLink.Protect = (flow, _, _) => protectedFlow = flow;
            pendingLink.Feed("primary", Identity(1, "SyntheticPrimary", 42000));
            pendingLink.Feed("primary", Snapshot(8));
            pendingLink.Feed(awaitingFlow, Identity(2, "SyntheticUnlinked", 42000));
            long? observation = pendingLink.View(true, 1, 0, 0, 0, true).DetectedIdentitySequence;
            check(!pendingLink.Tracker.Ready && observation != null, "An unknown character is decoded and waits for explicit account membership");
            for (int i = 0; i < 24; i++)
                pendingLink.Feed("background-" + i, Frame(1, 0x99, Array.Empty<byte>()));
            var pendingView = pendingLink.View(true, 1, 0, 0, 0, true);
            check(pendingView.DetectedCharacter == "SyntheticUnlinked" && pendingView.DetectedIdentitySequence == observation,
                "Other game connections cannot evict the newest identity while it awaits an explicit account link");
            check(protectedFlow == awaitingFlow, "Capture protects the decoded identity flow even before account association");
            pendingLink.RetireFlow(awaitingFlow);
            check(pendingLink.View(true, 1, 0, 0, 0, true).DetectedIdentitySequence == observation,
                "Idle flow retirement cannot discard the current decoded identity awaiting a link");
            if (!reuseFlow)
            {
                pendingLink.Feed("primary", Frame(1, 0x99, Array.Empty<byte>()));
                check(protectedFlow == awaitingFlow, "An older character's traffic cannot steal capture protection from the newest unlinked identity");
            }
            pendingLink.Execute(new("link", Name: "SyntheticUnlinked", IdentitySequence: observation));
            pendingLink.Feed(awaitingFlow, Snapshot(11));
            check(pendingLink.Tracker.Ready && pendingLink.Tracker.Profile.Pets[1007].CurrentSouls == 11,
                "The preserved identity can be explicitly linked after unrelated connection churn");
            pendingLink.Gap(awaitingFlow, true);
            pendingLink.RetireFlow(awaitingFlow);
            check(pendingLink.View(true, 1, 0, 0, 0, true).DetectedCharacter == null,
                "A real connection restart still discards the retained identity and cannot revive an older one");
        }
    }
}
