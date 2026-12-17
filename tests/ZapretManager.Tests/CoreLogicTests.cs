using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;

namespace ZapretManager.Tests
{
    internal static class Program
    {
        static int passed;
        static int failed;

        static int Main()
        {
            Run("CompareVersions orders semantic versions", TestCompareVersions);
            Run("IsNewerVersion handles edge cases", TestIsNewerVersion);
            Run("StrategyStats.Record preserves stability and jitter", TestStrategyStatsPreservesStability);
            Run("StrategyStats.SortStrategies ranks working/stable/low-ping first", TestStrategyStatsSorting);
            Run("NetworkProbe.FindFreePortRange respects bounds and exclusion", TestFindFreePortRange);
            Run("DnsManager.Presets have valid IPv4 addresses", TestDnsPresets);
            Run("Main WinDivert exclusion filter covers test port pool", TestMainWinwsExclusionAndPortPool);
            Run("Discord voice log parsing and IP Discovery packet format", TestDiscordVoiceLogAndIpDiscovery);
            Run("ParamTuningDialog selects all UDP/QUIC/STUN fakes without 6-item cap", TestUdpFakeCandidateFiltering);
            Run("StrategyStats priority tiers (DS+Voice+YT -> DS -> YT) and voice persistence", TestStrategyPriorityTiersAndVoicePersistence);
            Run("UpdateDropdownPopup formats GitHub release notes cleanly", TestUpdateReleaseNotesFormatting);
            Run("NetworkProbe.FindFreePortRange throws when pool 58200-58999 is exhausted", TestPortPoolExhaustion);
            Run("ParamTuningDialog rejects zero-hit and STUN-only fake candidates", TestParamTuningScoringAndStunIsolation);
            Run("Zapret.ApplyFakePairInDir copies atomically and rolls back on failure", TestAtomicFakeCopyAndPairRollback);
            Run("SelfUpdater.BuildUpdateScript avoids delayed expansion and verifies before cleanup", TestSelfUpdaterScriptHardening);
            Run("SelfUpdater selects Portable vs Light zip matching installation mode", TestSelfUpdaterPortableVsLightSelection);
            Run("SelfUpdater verifies single-file Portable zip and generates Portable update script", TestSelfUpdaterPortableScriptAndZipVerify);
            Run("Theme.ScaleDpi computes exact PerMonitorV2 factors and rejects invalid DPI", TestDpiScalingMath);
            Run("Zapret.PathContainsCyrillic detects Russian and non-ASCII paths accurately", TestPathCyrillicDetection);
            Run("PresetManager persists, sorts, and formats bypass presets accurately", TestPresetManagerPersistenceAndFormatting);
            Run("OnboardingEngine prefetch alternates disjoint port blocks cleanly", TestOnboardingPrefetchAlternatingSlots);
            Run("SmartWatchdog ignores stale logs and normal hangups while catching fresh voice failures", TestWatchdogLogTimestampAndFalsePositiveFiltering);
            Run("AppIcons dynamically tints brand shield and tray/app icons from accent color", TestDynamicAccentAppIcons);

            Console.WriteLine();
            Console.WriteLine(string.Format("TOTAL: {0} passed, {1} failed", passed, failed));
            return failed == 0 ? 0 : 1;
        }

        static void Run(string name, Action test)
        {
            try
            {
                test();
                passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        static void AssertTrue(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
        }

        static void AssertEqual<T>(T expected, T actual, string msg = "")
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(string.Format("{0} expected=<{1}> actual=<{2}>", msg, expected, actual));
        }

        static void TestCompareVersions()
        {
            AssertEqual(1, Math.Sign(VersionManager.CompareVersions("2.2.1", "2.2.0")), "2.2.1 > 2.2.0");
            AssertEqual(1, Math.Sign(VersionManager.CompareVersions("v2.0.0", "1.10.4")), "v2.0.0 > 1.10.4");
            AssertEqual(-1, Math.Sign(VersionManager.CompareVersions("1.9.0", "1.10.0")), "1.9.0 < 1.10.0");
            AssertEqual(0, Math.Sign(VersionManager.CompareVersions("2.2.1", "v2.2.1")), "2.2.1 == v2.2.1");
        }

        static void TestIsNewerVersion()
        {
            AssertEqual(true, VersionManager.IsNewerVersion("2.2.1", "2.2.0"), "newer");
            AssertEqual(false, VersionManager.IsNewerVersion("2.2.1", "2.2.1"), "same");
            AssertEqual(false, VersionManager.IsNewerVersion("2.1.0", "2.2.0"), "older");
            AssertEqual(true, VersionManager.IsNewerVersion("2.0.0", "не выбрана"), "not selected");
            AssertEqual(true, VersionManager.IsNewerVersion("2.0.0", "?"), "unknown");
            AssertEqual(false, VersionManager.IsNewerVersion("", "2.2.0"), "empty remote");
        }

        static void TestStrategyStatsPreservesStability()
        {
            string key = "__unit_test_strat_" + Guid.NewGuid().ToString("N");
            try
            {
                StrategyStats.Record(key, 4, 4, 4, 4, 120);
                StrategyStats.RecordStability(key, 100, 14, 115);

                StrategyStats.Record(key, 4, 4, 3, 4, 130);
                StrategyStatEntry entry = StrategyStats.Get(key);

                AssertTrue(entry != null, "entry should exist");
                AssertEqual(100, entry.StabilityPct, "StabilityPct preserved");
                AssertEqual(14L, entry.JitterMs, "JitterMs preserved");
                AssertEqual(130L, entry.AvgPingMs, "AvgPingMs updated");
                AssertEqual("100% (±14 мс)", entry.FormatStability(), "FormatStability");
                AssertTrue(entry.FormatSummary(8).Contains("100%"), "FormatSummary includes stability");

                StrategyStats.PenalizeStability(key, 40);
                AssertEqual(60, StrategyStats.Get(key).StabilityPct, "PenalizeStability lowers score");
            }
            finally
            {
                StrategyStats.Remove(key);
            }
        }

        static void TestStrategyStatsSorting()
        {
            string prefix = "__unit_sort_" + Guid.NewGuid().ToString("N") + "_";
            string sBroken = prefix + "broken";
            string sUnstable = prefix + "unstable";
            string sSlow = prefix + "slow";
            string sBest = prefix + "best";

            try
            {
                StrategyStats.Record(sBroken, 0, 4, 0, 4, -1);
                StrategyStats.Record(sUnstable, 4, 4, 4, 4, 50);
                StrategyStats.RecordStability(sUnstable, 33, 40, 50);
                StrategyStats.Record(sSlow, 4, 4, 4, 4, 300);
                StrategyStats.RecordStability(sSlow, 100, 10, 300);
                StrategyStats.Record(sBest, 4, 4, 4, 4, 90);
                StrategyStats.RecordStability(sBest, 100, 8, 90);

                List<string> sorted = StrategyStats.SortStrategies(new[] { sBroken, sSlow, sUnstable, sBest });

                AssertEqual(sBest, sorted[0], "rank 1");
                AssertEqual(sSlow, sorted[1], "rank 2");
                AssertEqual(sUnstable, sorted[2], "rank 3");
                AssertEqual(sBroken, sorted[3], "rank 4");
            }
            finally
            {
                StrategyStats.Remove(sBroken);
                StrategyStats.Remove(sUnstable);
                StrategyStats.Remove(sSlow);
                StrategyStats.Remove(sBest);
            }
        }

        static void TestFindFreePortRange()
        {
            var r1 = NetworkProbe.FindFreePortRange(100, 58200, 16);
            AssertTrue(r1.Start >= Zapret.IsolatedPortPoolStart && r1.End <= Zapret.IsolatedPortPoolEnd, "r1 inside isolated pool");
            AssertEqual(99, r1.End - r1.Start, "r1 span");
            AssertTrue(NetworkProbe.HasEnoughFreePorts(r1.Start, r1.End, 16), "r1 free");

            var r2 = NetworkProbe.FindFreePortRange(100, r1.Start, 16, excludeStart: r1.Start);
            AssertTrue(r2.Start != r1.Start, "r2 excludes r1");
            AssertTrue(r2.Start >= Zapret.IsolatedPortPoolStart && r2.End <= Zapret.IsolatedPortPoolEnd, "r2 inside isolated pool");
            AssertEqual(99, r2.End - r2.Start, "r2 span");
        }

        static void TestDnsPresets()
        {
            AssertTrue(DnsManager.Presets.Length >= 5, "at least 5 presets");
            AssertTrue(DnsManager.Presets[0].IsAuto, "first preset is Auto");
            for (int i = 1; i < DnsManager.Presets.Length; i++)
            {
                DnsPreset p = DnsManager.Presets[i];
                AssertTrue(!p.IsAuto, "non-auto preset");
                AssertTrue(IPAddress.TryParse(p.Primary, out _), "valid primary IP");
                AssertTrue(IPAddress.TryParse(p.Secondary, out _), "valid secondary IP");
            }
        }

        static void TestMainWinwsExclusionAndPortPool()
        {
            string filter = Zapret.GetMainWinwsExclusionFilter();
            AssertTrue(filter.Contains("!tcp or"), "exclusion filter uses WinDivert atom negation for tcp");
            AssertTrue(filter.Contains("!udp or"), "exclusion filter uses WinDivert atom negation for udp");
            AssertTrue(!filter.Contains("!("), "exclusion filter must not use unsupported !(...) group negation");
            AssertTrue(filter.Contains(Zapret.IsolatedPortPoolStart.ToString()), "filter contains pool start");
            AssertTrue(filter.Contains(Zapret.IsolatedPortPoolEnd.ToString()), "filter contains pool end");

            var range = NetworkProbe.FindFreePortRange(100, 59000, 16);
            AssertTrue(range.Start >= Zapret.IsolatedPortPoolStart && range.End <= Zapret.IsolatedPortPoolEnd,
                "FindFreePortRange stays inside excluded test pool when preferredStart=59000");
        }

        static void TestDiscordVoiceLogAndIpDiscovery()
        {
            string sampleLog =
                "[2026-12-06 04:52:30.360] [info] [RTCControlSocket(default)] [CONNECT] wss://c-bom10-a14f0ea4.discord.media:2053/\n" +
                "[2026-12-06 04:52:31.423] [info] [RTCConnection(1, default)] RTC connected to media server: 104.29.139.119:19329\n" +
                "[2026-12-06 04:52:50.205] [info] [RTCControlSocket(default)] [CONNECT] wss://c-arn07-49e1301e.discord.media:2087/\n" +
                "[2026-12-06 04:52:50.463] [info] [Connection(default)] Creating connection to 104.29.136.189:19325 with audio ssrc: 14328\n" +
                "[2026-12-06 04:52:50.588] [info] [RTCConnection(1, default)] RTC connected to media server: 104.29.136.189:19325\n";

            DiscordVoiceEndpointInfo parsed = SmartWatchdog.ParseDiscordVoiceEndpointFromLog(sampleLog);
            AssertTrue(parsed.HasMediaWss, "HasMediaWss should be true");
            AssertTrue(parsed.HasVoiceUdp, "HasVoiceUdp should be true");
            AssertEqual("wss://c-arn07-49e1301e.discord.media:2087/?v=8", parsed.MediaWssUrl, "Latest MediaWssUrl");
            AssertEqual("104.29.136.189", parsed.VoiceIp, "Latest VoiceIp");
            AssertEqual(19325, parsed.VoicePort, "Latest VoicePort");

            DiscordVoiceEndpointInfo empty = SmartWatchdog.ParseDiscordVoiceEndpointFromLog("");
            AssertTrue(!empty.HasMediaWss, "Empty log HasMediaWss false");
            AssertTrue(!empty.HasVoiceUdp, "Empty log HasVoiceUdp false");

            byte[] req = NetworkProbe.BuildDiscordIpDiscoveryPacket(0x12345678u);
            AssertEqual(74, req.Length, "IP Discovery length");
            AssertEqual((byte)0x00, req[0], "req[0]");
            AssertEqual((byte)0x01, req[1], "req[1]");
            AssertEqual((byte)0x00, req[2], "req[2]");
            AssertEqual((byte)0x46, req[3], "req[3]");
            AssertEqual((byte)0x12, req[4], "req[4]");
            AssertEqual((byte)0x34, req[5], "req[5]");
            AssertEqual((byte)0x56, req[6], "req[6]");
            AssertEqual((byte)0x78, req[7], "req[7]");
            for (int i = 8; i < req.Length; i++)
                AssertEqual((byte)0x00, req[i], "req zero padding at " + i);

            byte[] validResp = new byte[74];
            validResp[0] = 0x00;
            validResp[1] = 0x02;
            validResp[2] = 0x00;
            validResp[3] = 0x46;
            validResp[4] = 0x12;
            validResp[5] = 0x34;
            validResp[6] = 0x56;
            validResp[7] = 0x78;
            AssertTrue(NetworkProbe.IsValidDiscordIpDiscoveryResponse(validResp, 74, 0x12345678u), "Valid response");
            AssertTrue(!NetworkProbe.IsValidDiscordIpDiscoveryResponse(validResp, 74, 0x12345679u), "Mismatched SSRC rejected");
            AssertTrue(!NetworkProbe.IsValidDiscordIpDiscoveryResponse(req, 74, 0x12345678u), "Request type rejected");
            AssertTrue(!NetworkProbe.IsValidDiscordIpDiscoveryResponse(validResp, 73, 0x12345678u), "Short packet rejected");
        }

        static void TestUdpFakeCandidateFiltering()
        {
            string[] all27 = new[]
            {
                "ACTIVE_DISCORD_UDP",
                "ACTIVE_GAME_UDP",
                "quic_initial_4pda_to",
                "quic_initial_5ka_ru",
                "quic_initial_lemana_pro",
                "quic_initial_rutube_ru",
                "quic_initial_steamcommunity_com",
                "quic_initial_steamstatic_com",
                "quic_initial_steam_chat_com",
                "quic_initial_tencent_com",
                "quic_initial_www_google_com",
                "quic_initial_www_google_com_2",
                "quic_initial_www_google_com_3",
                "stun",
                "stun2",
                "tls_clienthello_4pda_to",
                "tls_clienthello_5ka_ru",
                "tls_clienthello_awswaf_com",
                "tls_clienthello_max_ru",
                "tls_clienthello_sochi_park",
                "tls_clienthello_steamstatic_com",
                "tls_clienthello_steam_chat_com",
                "tls_clienthello_teamspeak_com",
                "tls_clienthello_www_google_com",
                "tls_clienthello_www_google_com_2",
                "tls_clienthello_www_google_com_3",
                "tls_clienthello_www_sferum_ru"
            };

            List<string> udp = ParamTuningDialog.FilterUdpFakeCandidates(all27);
            AssertEqual(13, udp.Count, "All 13 UDP/QUIC/STUN candidates without 6-item cap");
            AssertEqual("quic_initial_www_google_com", udp[0], "Preferred first item");
            AssertTrue(udp.Contains("quic_initial_lemana_pro"), "Includes quic_initial_lemana_pro");
            AssertTrue(udp.Contains("quic_initial_steamcommunity_com"), "Includes quic_initial_steamcommunity_com");
            AssertTrue(udp.Contains("quic_initial_tencent_com"), "Includes quic_initial_tencent_com");
            AssertTrue(udp.Contains("stun"), "Includes stun");
            AssertTrue(udp.Contains("stun2"), "Includes stun2");
            foreach (string item in udp)
            {
                AssertTrue(!item.StartsWith("tls_", StringComparison.OrdinalIgnoreCase), "Excludes tls_* item: " + item);
                AssertTrue(!item.StartsWith("ACTIVE_", StringComparison.OrdinalIgnoreCase), "Excludes ACTIVE_* item: " + item);
            }

            List<string> fallback = ParamTuningDialog.FilterUdpFakeCandidates(new[] { "ACTIVE_DISCORD_UDP", "tls_clienthello_www_google_com" });
            AssertEqual(1, fallback.Count, "Fallback returns non-ACTIVE item when no UDP files exist");
            AssertEqual("tls_clienthello_www_google_com", fallback[0], "Fallback value");
        }

        static void TestStrategyPriorityTiersAndVoicePersistence()
        {
            string prefix = "__unit_tier_" + Guid.NewGuid().ToString("N") + "_";
            string sTier6 = prefix + "t6_ds_voice4_yt";
            string sTier5 = prefix + "t5_ds_voice2_yt";
            string sTier4 = prefix + "t4_ds_voice4_only";
            string sTier3 = prefix + "t3_ds_voice0_yt";
            string sTier2 = prefix + "t2_ds_only";
            string sTier1 = prefix + "t1_yt_only";
            string sTier0 = prefix + "t0_broken";

            try
            {
                StrategyStats.Record(sTier0, 0, 3, 0, 4, -1, ytVideoOk: false);

                StrategyStats.Record(sTier1, 3, 3, 0, 4, 40, ytVideoOk: true);
                StrategyStats.RecordStability(sTier1, 100, 0, 40);

                StrategyStats.Record(sTier2, 0, 3, 4, 4, 35, ytVideoOk: false);
                StrategyStats.RecordStability(sTier2, 70, 5, 35);

                StrategyStats.Record(sTier3, 3, 3, 4, 4, 30, ytVideoOk: true);
                StrategyStats.RecordVoice(sTier3, 0, 4, -1, false, true, true);
                StrategyStats.RecordStability(sTier3, 45, 2, 30);

                StrategyStats.Record(sTier4, 0, 3, 4, 4, 55, ytVideoOk: false);
                StrategyStats.RecordVoice(sTier4, 4, 4, 42, false, true, true);
                StrategyStats.RecordStability(sTier4, 80, 3, 55);

                StrategyStats.Record(sTier5, 3, 3, 4, 4, 62, ytVideoOk: true);
                StrategyStats.RecordVoice(sTier5, 2, 4, 45, false, true, true);
                StrategyStats.RecordStability(sTier5, 65, 15, 62);

                StrategyStats.Record(sTier6, 3, 3, 4, 4, 45, ytVideoOk: true);
                StrategyStats.RecordVoice(sTier6, 4, 4, 43, false, true, true);
                StrategyStats.RecordStability(sTier6, 95, 1, 45);

                List<string> sorted = StrategyStats.SortStrategies(new[]
                {
                    sTier0, sTier3, sTier1, sTier5, sTier2, sTier6, sTier4
                });

                AssertEqual(sTier6, sorted[0], "Rank 1: DS + Voice 4/4 + YT video");
                AssertEqual(sTier5, sorted[1], "Rank 2: DS + Voice 2/4 + YT video");
                AssertEqual(sTier4, sorted[2], "Rank 3: DS + Voice 4/4 only");
                AssertEqual(sTier3, sorted[3], "Rank 4: DS TCP + YT video (Voice 0/4)");
                AssertEqual(sTier2, sorted[4], "Rank 5: DS TCP only");
                AssertEqual(sTier1, sorted[5], "Rank 6: YT video only");
                AssertEqual(sTier0, sorted[6], "Rank 7: broken");

                StrategyStats.Record(sTier6, 2, 3, 4, 4, 48, ytVideoOk: null);
                StrategyStatEntry kept = StrategyStats.Get(sTier6);
                AssertEqual(4, kept.VoiceUdpReplies, "VoiceUdpReplies preserved after Record");
                AssertEqual(4, kept.VoiceUdpSent, "VoiceUdpSent preserved after Record");
                AssertTrue(kept.YouTubeVideoTested && kept.YouTubeVideoOk, "YouTubeVideoOk preserved when ytVideoOk=null");
                AssertEqual("4/4", kept.FormatVoice(), "FormatVoice 4/4");

                AssertEqual("2/4", StrategyStats.Get(sTier5).FormatVoice(), "FormatVoice 2/4");
                AssertEqual("—", StrategyStats.Get(sTier2).FormatVoice(), "FormatVoice dash when untested");

                StrategyStats.RecordVoice(sTier2, 0, 4, -1, false, true, false);
                AssertEqual("0/4 !WS", StrategyStats.Get(sTier2).FormatVoice(), "FormatVoice 0/4 !WS");

                StrategyStats.RecordVoice(sTier1, 1, 1, 30, true, false, false);
                AssertEqual("STUN", StrategyStats.Get(sTier1).FormatVoice(), "FormatVoice STUN fallback");
            }
            finally
            {
                StrategyStats.Remove(sTier0);
                StrategyStats.Remove(sTier1);
                StrategyStats.Remove(sTier2);
                StrategyStats.Remove(sTier3);
                StrategyStats.Remove(sTier4);
                StrategyStats.Remove(sTier5);
                StrategyStats.Remove(sTier6);
            }
        }

        static void TestUpdateReleaseNotesFormatting()
        {
            AssertTrue(WhatsNewDialog.CurrentChanges != null && WhatsNewDialog.CurrentChanges.Length >= 4, "CurrentChanges populated");
            AssertEqual("", UpdateDropdownPopup.FormatReleaseNotes(null), "Null notes");
            AssertEqual("", UpdateDropdownPopup.FormatReleaseNotes("   \r\n  "), "Whitespace notes");

            string raw = "## What's new\r\n---\r\n- **Voice** `UDP` test\r\n* Item 2\r\n\r\n\r\nLine 3";
            string formatted = UpdateDropdownPopup.FormatReleaseNotes(raw);
            AssertTrue(!formatted.Contains("##"), "Strips markdown headings");
            AssertTrue(!formatted.Contains("---"), "Strips markdown horizontal rules");
            AssertTrue(!formatted.Contains("**"), "Strips bold markers");
            AssertTrue(!formatted.Contains("`"), "Strips backticks");
            AssertTrue(!formatted.Contains("\n\n\n"), "Collapses triple newlines");
            AssertTrue(formatted.Contains("• Voice UDP test"), "Converts dash bullet to dot bullet");
            AssertTrue(formatted.Contains("• Item 2"), "Converts asterisk bullet to dot bullet");

            AssertTrue(WhatsNewDialog.BuiltInReleaseNotes.Contains("Что нового в " + SelfUpdater.CurrentVersion), "BuiltInReleaseNotes contains heading");
            AssertTrue(WhatsNewDialog.BuiltInReleaseNotes.Contains("акцент"), "BuiltInReleaseNotes mentions accent icon");
            string formattedBuiltIn = UpdateDropdownPopup.FormatReleaseNotes(WhatsNewDialog.BuiltInReleaseNotes);
            AssertTrue(formattedBuiltIn.Contains("• "), "BuiltInReleaseNotes formats bullets");
            AssertTrue(!formattedBuiltIn.Contains("##"), "BuiltInReleaseNotes strips ##");
            AssertTrue(!formattedBuiltIn.Contains("---"), "BuiltInReleaseNotes strips ---");

            string fullGithubBody =
                "## Что нового в 2.5.0\r\n" +
                "---\r\n" +
                "- **Иконка в цвет вашего акцента.** Обновлена.\r\n" +
                "- **Обновлённый внешний вид.** Улучшен.\r\n" +
                "\r\n---\r\n\r\n" +
                "## Какой архив скачать\r\n\r\n" +
                "- **`ZapretManager-v2.5.0-portable-win-x64.zip`** — автономная.\r\n\r\n" +
                "---\r\n\r\n" +
                "## Проверка целостности и открытая сборка\r\n\r\n" +
                "| Файл | SHA-256 | VirusTotal |\r\n|---|---|---|\r\n" +
                "| `app.zip` | `abcd` | [Открыть отчёт](https://www.virustotal.com/gui/file/abcd) |\r\n\r\n" +
                "---\r\n\r\n" +
                "## Важно перед запуском\r\n\r\n- SmartScreen.";
            string strippedNotes = UpdateDropdownPopup.FormatReleaseNotes(fullGithubBody);
            AssertTrue(strippedNotes.Contains("• Иконка в цвет вашего акцента."), "Keeps changelog bullets");
            AssertTrue(!strippedNotes.Contains("Какой архив скачать"), "Strips download archive section");
            AssertTrue(!strippedNotes.Contains("Проверка целостности"), "Strips integrity section");
            AssertTrue(!strippedNotes.Contains("SHA-256"), "Strips SHA-256 table");
            AssertTrue(!strippedNotes.Contains("VirusTotal"), "Strips VirusTotal column");
            AssertTrue(!strippedNotes.Contains("Важно перед запуском"), "Strips launch warning footer");

            GitHubReleaseInfo parsed = SelfUpdater.ParseReleaseJson("{\"tag_name\":\"v2.3.0\",\"body\":\"## Test\\r\\n---\\r\\n- Hello\"}");
            AssertEqual("2.3.0", parsed.CleanVersion, "ParseReleaseJson extracts CleanVersion");
            AssertEqual("## Test\r\n---\r\n- Hello", parsed.ReleaseNotes, "ParseReleaseJson extracts ReleaseNotes");
        }

        static void TestPortPoolExhaustion()
        {
            HashSet<int> allBusy = new HashSet<int>();
            for (int p = Zapret.IsolatedPortPoolStart; p <= Zapret.IsolatedPortPoolEnd; p++)
                allBusy.Add(p);

            bool threw = false;
            try
            {
                NetworkProbe.FindFreePortRange(100, Zapret.IsolatedPortPoolStart, 16, -1, allBusy);
            }
            catch (IsolatedPortExhaustedException)
            {
                threw = true;
            }
            AssertTrue(threw, "FindFreePortRange throws IsolatedPortExhaustedException when 58200-58999 is full");

            HashSet<int> partialBusy = new HashSet<int>();
            for (int p = Zapret.IsolatedPortPoolStart; p < 58900; p++)
                partialBusy.Add(p);

            var r = NetworkProbe.FindFreePortRange(100, Zapret.IsolatedPortPoolStart, 16, -1, partialBusy);
            AssertEqual(58900, r.Start, "Selects last remaining pool block 58900");
            AssertEqual(58999, r.End, "Ends strictly at 58999");
        }

        static void TestParamTuningScoringAndStunIsolation()
        {
            var zeroHit = new ParamTuningDialog.TuningProbeOutcome
            {
                OkCount = 0,
                TotalCount = 5,
                AvgMs = -1,
                VoiceOk = false,
                VoiceReplies = 0,
                VoiceSent = 3,
                VoiceMs = -1,
                UsedFallbackStun = false,
                Error = null
            };
            AssertEqual(false, ParamTuningDialog.IsIpsetCandidateViable(zeroHit), "Zero-hit IPSet rejected");
            AssertEqual(0, ParamTuningDialog.ScoreIpsetCandidate(zeroHit), "Zero-hit IPSet score=0");
            AssertEqual(false, ParamTuningDialog.IsYoutubeWsCandidateViable(zeroHit), "Zero-hit YouTube WS rejected");
            AssertEqual(0, ParamTuningDialog.ScoreYoutubeWsCandidate(zeroHit), "Zero-hit YouTube WS score=0");
            AssertEqual(false, ParamTuningDialog.IsDiscordFakeCandidateViable(zeroHit), "Zero-hit Discord fake rejected");
            AssertEqual(0, ParamTuningDialog.ScoreDiscordFakeCandidate(zeroHit), "Zero-hit Discord fake score=0");
            AssertEqual(false, ParamTuningDialog.IsBetterCandidate(0, 10, 0, long.MaxValue), "Score 0 never wins");

            var stunOnly = new ParamTuningDialog.TuningProbeOutcome
            {
                OkCount = 0,
                TotalCount = 3,
                AvgMs = 45,
                VoiceOk = true,
                VoiceReplies = 1,
                VoiceSent = 1,
                VoiceMs = 40,
                UsedFallbackStun = true,
                Error = null
            };
            AssertEqual(false, ParamTuningDialog.IsIpsetCandidateViable(stunOnly), "STUN-only does not qualify IPSet");
            AssertEqual(0, ParamTuningDialog.ScoreIpsetCandidate(stunOnly), "STUN-only IPSet score=0");
            AssertEqual(false, ParamTuningDialog.IsDiscordFakeCandidateViable(stunOnly), "STUN does not qualify Discord fake");
            AssertEqual(0, ParamTuningDialog.ScoreDiscordFakeCandidate(stunOnly), "STUN Discord fake score=0");

            var stunWithHttp = new ParamTuningDialog.TuningProbeOutcome
            {
                OkCount = 3,
                TotalCount = 3,
                AvgMs = 60,
                VoiceOk = true,
                VoiceReplies = 1,
                VoiceSent = 1,
                VoiceMs = 35,
                UsedFallbackStun = true,
                Error = null
            };
            AssertEqual(true, ParamTuningDialog.IsIpsetCandidateViable(stunWithHttp), "HTTP+STUN IPSet viable from HTTP");
            AssertEqual(30, ParamTuningDialog.ScoreIpsetCandidate(stunWithHttp), "STUN adds zero bonus to IPSet score");
            AssertEqual(false, ParamTuningDialog.IsDiscordFakeCandidateViable(stunWithHttp), "HTTP+STUN cannot elect Discord fake");

            var realFullVoice = new ParamTuningDialog.TuningProbeOutcome
            {
                OkCount = 2,
                TotalCount = 3,
                AvgMs = 55,
                VoiceOk = true,
                VoiceReplies = 3,
                VoiceSent = 3,
                VoiceMs = 42,
                UsedFallbackStun = false,
                Error = null
            };
            var realPartialVoice = new ParamTuningDialog.TuningProbeOutcome
            {
                OkCount = 2,
                TotalCount = 3,
                AvgMs = 30,
                VoiceOk = true,
                VoiceReplies = 2,
                VoiceSent = 3,
                VoiceMs = 28,
                UsedFallbackStun = false,
                Error = null
            };
            AssertEqual(true, ParamTuningDialog.IsDiscordFakeCandidateViable(realFullVoice), "Real voice Discord fake viable");
            int sFull = ParamTuningDialog.ScoreDiscordFakeCandidate(realFullVoice);
            int sPartial = ParamTuningDialog.ScoreDiscordFakeCandidate(realPartialVoice);
            AssertEqual(370, sFull, "Full voice score=370");
            AssertEqual(220, sPartial, "Partial voice score=220");
            AssertEqual(true, ParamTuningDialog.IsBetterCandidate(sFull, 42, sPartial, 28), "Full voice beats partial");
            AssertEqual(true, ParamTuningDialog.IsBetterCandidate(sFull, 30, sFull, 42), "Equal score breaks tie by lower latency");
        }

        static void TestAtomicFakeCopyAndPairRollback()
        {
            string dir = Path.Combine(Path.GetTempPath(), "zm_fake_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string dActive = Path.Combine(dir, "ACTIVE_DISCORD_UDP.bin");
                string gActive = Path.Combine(dir, "ACTIVE_GAME_UDP.bin");
                File.WriteAllText(dActive, "orig_d");
                File.WriteAllText(gActive, "orig_g");
                File.WriteAllText(Path.Combine(dir, "good1.bin"), "new_d");
                File.WriteAllText(Path.Combine(dir, "good2.bin"), "new_g");

                AssertEqual(false, Zapret.AtomicCopyFile(Path.Combine(dir, "missing.bin"), dActive), "Missing source returns false");
                AssertEqual("orig_d", File.ReadAllText(dActive), "Original active file kept on missing source");

                AssertEqual(false, Zapret.ApplyFakePairInDir(dir, "ACTIVE_DISCORD_UDP.bin", "good1", "ACTIVE_GAME_UDP.bin", "missing_game"),
                    "Pair rejects missing second fake");
                AssertEqual("orig_d", File.ReadAllText(dActive), "First file untouched when second missing");
                AssertEqual("orig_g", File.ReadAllText(gActive), "Second file untouched when missing");

                using (FileStream fsLock = new FileStream(gActive, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    AssertEqual(false, Zapret.ApplyFakePairInDir(dir, "ACTIVE_DISCORD_UDP.bin", "good1", "ACTIVE_GAME_UDP.bin", "good2"),
                        "Pair returns false when second target is locked");
                }
                AssertEqual("orig_d", File.ReadAllText(dActive), "First file rolled back when second write fails");
                AssertEqual("orig_g", File.ReadAllText(gActive), "Second file unchanged after failed move");

                AssertEqual(true, Zapret.ApplyFakePairInDir(dir, "ACTIVE_DISCORD_UDP.bin", "good1", "ACTIVE_GAME_UDP.bin", "good2"),
                    "Pair succeeds once lock released");
                AssertEqual("new_d", File.ReadAllText(dActive), "First file updated cleanly");
                AssertEqual("new_g", File.ReadAllText(gActive), "Second file updated cleanly");
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        static void TestSelfUpdaterScriptHardening()
        {
            string script = SelfUpdater.BuildUpdateScript(
                12345,
                @"C:\Apps!\ZapretManager",
                @"C:\Temp\ext",
                @"C:\Temp\ext_root",
                @"C:\Data\update_backup\id1",
                @"C:\Data\logs",
                @"C:\Data\logs\update.log",
                @"C:\Data\pending_update_backup.txt",
                "v2.3.1");

            AssertTrue(!script.Contains("enabledelayedexpansion"), "Must not use enabledelayedexpansion (! paths)");
            AssertTrue(script.Contains(@"C:\Apps!\ZapretManager"), "Preserves ! in path");
            AssertTrue(script.Contains("ZapretManager.exe"), "Includes ZapretManager.exe");
            AssertTrue(script.Contains("ZapretManager.dll"), "Includes ZapretManager.dll");
            AssertTrue(script.Contains("ZapretManager.deps.json"), "Includes ZapretManager.deps.json");
            AssertTrue(script.Contains("ZapretManager.runtimeconfig.json"), "Includes ZapretManager.runtimeconfig.json");
            AssertTrue(script.Contains(":rollback"), "Includes rollback label");
            AssertTrue(script.Contains(":launch_failed"), "Includes launch_failed label");
            AssertTrue(script.Contains(":backup_failed"), "Includes backup_failed label");
            AssertTrue(script.Contains("[VERIFY_OK]"), "Includes VERIFY_OK log");
            AssertTrue(script.Contains("[LAUNCH_OK]"), "Includes LAUNCH_OK log");

            int idxStart = script.IndexOf("start \"\"", StringComparison.Ordinal);
            int idxRmBak = script.IndexOf("rmdir /S /Q \"%BAK_DIR%\"", StringComparison.Ordinal);
            AssertTrue(idxStart > 0 && idxRmBak > idxStart, "Starts new EXE before deleting backup");
        }

        static void TestSelfUpdaterPortableVsLightSelection()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "zm_port_chk_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string exePath = Path.Combine(tempDir, "ZapretManager.exe");
                string dllPath = Path.Combine(tempDir, "ZapretManager.dll");
                File.WriteAllText(exePath, "exe");
                AssertEqual(true, SelfUpdater.IsPortableInstallationDir(tempDir), "EXE without DLL is Portable");

                File.WriteAllText(dllPath, "dll");
                AssertEqual(false, SelfUpdater.IsPortableInstallationDir(tempDir), "EXE with DLL is Light");
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }

            string jsonPortableFirst =
                "{\"tag_name\":\"v2.3.1\",\"assets\":[" +
                "{\"name\":\"ZapretManager-v2.3.1-win-x64-portable.zip\",\"browser_download_url\":\"https://example.com/portable.zip\",\"size\":65000000}," +
                "{\"name\":\"ZapretManager-v2.3.1-win-x64-light.zip\",\"browser_download_url\":\"https://example.com/light.zip\",\"size\":600000}" +
                "]}";
            GitHubReleaseInfo rLightFromFirst = SelfUpdater.ParseReleaseJson(jsonPortableFirst, preferPortable: false);
            GitHubReleaseInfo rPortFromFirst = SelfUpdater.ParseReleaseJson(jsonPortableFirst, preferPortable: true);
            AssertEqual("ZapretManager-v2.3.1-win-x64-light.zip", rLightFromFirst.ZipFileName, "Light chooses light zip even if portable appears first");
            AssertEqual("ZapretManager-v2.3.1-win-x64-portable.zip", rPortFromFirst.ZipFileName, "Portable chooses portable zip");

            string jsonLightFirst =
                "{\"tag_name\":\"v2.3.1\",\"assets\":[" +
                "{\"name\":\"ZapretManager-v2.3.1-win-x64-light.zip\",\"browser_download_url\":\"https://example.com/light.zip\",\"size\":600000}," +
                "{\"name\":\"ZapretManager-v2.3.1-win-x64-portable.zip\",\"browser_download_url\":\"https://example.com/portable.zip\",\"size\":65000000}" +
                "]}";
            GitHubReleaseInfo rLightFromSecond = SelfUpdater.ParseReleaseJson(jsonLightFirst, preferPortable: false);
            GitHubReleaseInfo rPortFromSecond = SelfUpdater.ParseReleaseJson(jsonLightFirst, preferPortable: true);
            AssertEqual("ZapretManager-v2.3.1-win-x64-light.zip", rLightFromSecond.ZipFileName, "Light chooses light zip");
            AssertEqual("ZapretManager-v2.3.1-win-x64-portable.zip", rPortFromSecond.ZipFileName, "Portable chooses portable zip even if light appears first");

            string jsonLegacy =
                "{\"tag_name\":\"v2.3.0\",\"assets\":[" +
                "{\"name\":\"ZapretManager-v2.3.0-win-x64.zip\",\"browser_download_url\":\"https://example.com/legacy.zip\",\"size\":590000}" +
                "]}";
            AssertEqual("ZapretManager-v2.3.0-win-x64.zip", SelfUpdater.ParseReleaseJson(jsonLegacy, preferPortable: false).ZipFileName, "Legacy fallback for Light");
            AssertEqual("ZapretManager-v2.3.0-win-x64.zip", SelfUpdater.ParseReleaseJson(jsonLegacy, preferPortable: true).ZipFileName, "Legacy fallback for Portable");
        }

        static void TestSelfUpdaterPortableScriptAndZipVerify()
        {
            string script = SelfUpdater.BuildUpdateScript(
                12345,
                @"C:\Apps!\ZapretManager",
                @"C:\Temp\ext",
                @"C:\Temp\ext_root",
                @"C:\Data\update_backup\id2",
                @"C:\Data\logs",
                @"C:\Data\logs\update.log",
                @"C:\Data\pending_update_backup.txt",
                "v2.3.1",
                isPortable: true);

            AssertTrue(!script.Contains("enabledelayedexpansion"), "Portable script must not use enabledelayedexpansion");
            AssertTrue(script.Contains("ZapretManager.exe"), "Portable script verifies ZapretManager.exe");
            AssertTrue(!script.Contains("ZapretManager.dll"), "Portable script does not require ZapretManager.dll");
            AssertTrue(!script.Contains("ZapretManager.deps.json"), "Portable script does not require deps.json");
            AssertTrue(!script.Contains("ZapretManager.runtimeconfig.json"), "Portable script does not require runtimeconfig.json");
            AssertTrue(script.Contains(":rollback"), "Portable script includes rollback");
            AssertTrue(script.Contains(":launch_failed"), "Portable script includes launch_failed");
            AssertTrue(script.Contains(":backup_failed"), "Portable script includes backup_failed");
            AssertTrue(script.Contains("[VERIFY_OK]"), "Portable script includes VERIFY_OK");
            AssertTrue(script.Contains("[LAUNCH_OK]"), "Portable script includes LAUNCH_OK");

            int idxStart = script.IndexOf("start \"\"", StringComparison.Ordinal);
            int idxRmBak = script.IndexOf("rmdir /S /Q \"%BAK_DIR%\"", StringComparison.Ordinal);
            AssertTrue(idxStart > 0 && idxRmBak > idxStart, "Portable script starts new EXE before deleting backup");

            string tempZip = Path.Combine(Path.GetTempPath(), "zm_port_zip_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                using (ZipArchive arc = ZipFile.Open(tempZip, ZipArchiveMode.Create))
                {
                    ZipArchiveEntry e = arc.CreateEntry("ZapretManager.exe");
                    using (Stream s = e.Open())
                    using (StreamWriter w = new StreamWriter(s))
                        w.Write("portable_exe_payload");
                }

                GitHubApiHelper.VerifyDownloadedZip(tempZip, null, 0, requireManagerBinaries: true, requireManagedDll: false);

                bool rejectedWithoutDll = false;
                try
                {
                    GitHubApiHelper.VerifyDownloadedZip(tempZip, null, 0, requireManagerBinaries: true, requireManagedDll: true);
                }
                catch (InvalidDataException)
                {
                    rejectedWithoutDll = true;
                }
                AssertTrue(rejectedWithoutDll, "Light verification rejects zip missing ZapretManager.dll");
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        static void TestDpiScalingMath()
        {
            AssertEqual(100, Theme.ScaleDpi(100, 96), "96 DPI keeps 100%");
            AssertEqual(125, Theme.ScaleDpi(100, 120), "120 DPI scales to 125%");
            AssertEqual(150, Theme.ScaleDpi(100, 144), "144 DPI scales to 150%");
            AssertEqual(175, Theme.ScaleDpi(100, 168), "168 DPI scales to 175%");
            AssertEqual(200, Theme.ScaleDpi(100, 192), "192 DPI scales to 200%");
            AssertEqual(100, Theme.ScaleDpi(100, 0), "zero DPI falls back to 96");
            AssertEqual(100, Theme.ScaleDpi(100, -1), "negative DPI falls back to 96");
        }

        static void TestPathCyrillicDetection()
        {
            AssertEqual(false, Zapret.PathContainsCyrillic(@"C:\ProgramData\ZapretManager"), "ASCII path passes cleanly");
            AssertEqual(false, Zapret.PathContainsCyrillic(@"C:\Program Files\ZapretManager"), "ASCII path with spaces passes cleanly");
            AssertEqual(false, Zapret.PathContainsCyrillic(""), "empty string is false");
            AssertEqual(true, Zapret.PathContainsCyrillic(@"C:\Users\Иван\AppData\Local\ZapretManager"), "Russian username triggers Cyrillic check");
            AssertEqual(true, Zapret.PathContainsCyrillic(@"D:\Папка\zapret"), "Russian folder triggers Cyrillic check");
        }

        static void TestPresetManagerPersistenceAndFormatting()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "zm_preset_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string tempJson = Path.Combine(tempDir, "presets.json");
            try
            {
                BypassPreset slow = new BypassPreset
                {
                    Id = "p1",
                    Name = "general (ALT2)",
                    Strategy = "general (ALT2)",
                    IpsetMode = "loaded",
                    YoutubeWsMode = "ws-disorder",
                    DiscordOk = true,
                    YouTubeOk = true,
                    VoiceTested = true,
                    VoiceOk = false,
                    AvgPingMs = 95,
                    PriorityTier = 3,
                    Verified = true
                };
                BypassPreset best = new BypassPreset
                {
                    Id = "p2",
                    Name = "general (ALT)",
                    Strategy = "general (ALT)",
                    IpsetMode = "none",
                    YoutubeWsMode = "ws-fake",
                    DiscordFake = "quic_initial_www_google_com",
                    DiscordOk = true,
                    YouTubeOk = true,
                    VoiceTested = true,
                    VoiceOk = true,
                    AvgPingMs = 42,
                    VoicePingMs = 38,
                    PriorityTier = 6,
                    Verified = true,
                    ServerPings = new List<string> { "DiscordMain: 34 мс", "YouTubeWeb: 48 мс" }
                };

                PresetManager.SaveToFile(tempJson, new[] { slow, best });
                List<BypassPreset> loaded = PresetManager.LoadFromFile(tempJson);
                AssertEqual(2, loaded.Count, "saved presets count matches");
                AssertEqual("general (ALT)", loaded[0].Strategy, "highest PriorityTier preset sorts first");
                AssertEqual("DS • Голос • YT", loaded[0].ShortBadges(), "ShortBadges formats voice+DS+YT");
                AssertTrue(loaded[0].FullTooltipBody().Contains("quic_initial_www_google_com"), "tooltip includes tuned fake packet");
                AssertTrue(loaded[0].WorksSummary().Contains("38 мс"), "WorksSummary includes voice ping");
                AssertTrue(loaded[0].ServerPings != null && loaded[0].ServerPings.Count == 2, "ServerPings persisted through JSON");
                AssertTrue(loaded[0].FullTooltipBody().Contains("Серверы:"), "tooltip includes servers section");
                AssertTrue(loaded[0].FullTooltipBody().Contains("DiscordMain: 34 мс"), "tooltip includes per-server ping");
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
        }

        static void TestOnboardingPrefetchAlternatingSlots()
        {
            AssertEqual(OnboardingEngine.SecondaryPortStart, OnboardingEngine.NextAlternatingPortStart(OnboardingEngine.PrimaryPortStart), "58200 alternates to 58300");
            AssertEqual(OnboardingEngine.PrimaryPortStart, OnboardingEngine.NextAlternatingPortStart(OnboardingEngine.SecondaryPortStart), "58300 alternates back to 58200");

            var r1 = NetworkProbe.FindFreePortRange(100, OnboardingEngine.PrimaryPortStart, 16, 0);
            var r2 = NetworkProbe.FindFreePortRange(100, OnboardingEngine.SecondaryPortStart, 16, r1.Start);
            AssertTrue(r1.Start > 0 && r2.Start > 0, "both allocated ranges are positive");
            AssertTrue(r1.End < r2.Start || r2.End < r1.Start, "alternating port blocks must be strictly disjoint");
        }

        static void TestWatchdogLogTimestampAndFalsePositiveFiltering()
        {
            DateTime now = new DateTime(2026, 12, 8, 13, 58, 0, DateTimeKind.Local);

            string staleHangupLog =
                "[2026-12-07 20:59:07.381] [info]  [RTCConnection(1, default)] RTC connection state: RTC_CONNECTED => RTC_DISCONNECTED\n" +
                "[2026-12-07 20:59:07.382] [info]  [RTCConnection(1, default)] RTC media connection state change: RTC_DISCONNECTED => DISCONNECTED\n" +
                "[2026-12-07 20:59:07.629] [info]  [RTCConnection(2, stream)] RTC connection state: RTC_CONNECTED => RTC_DISCONNECTED\n" +
                "[2026-12-07 20:59:07.632] [info]  [RTCConnection(2, stream)] RTC media connection state change: RTC_DISCONNECTED => DISCONNECTED\n";
            AssertEqual(0, SmartWatchdog.CountRecentVoiceFailuresInLogText(staleHangupLog, now, TimeSpan.FromMinutes(2)),
                "Yesterday hangup lines must not trigger voice disconnects");

            string freshNormalHangupLog =
                "[2026-12-08 13:57:50.100] [info]  [RTCConnection(1, default)] RTC connection state: RTC_CONNECTED => RTC_DISCONNECTED\n" +
                "[2026-12-08 13:57:50.102] [info]  [RTCConnection(1, default)] RTC media connection state change: RTC_DISCONNECTED => DISCONNECTED\n" +
                "[2026-12-08 13:57:51.000] [info]  [VoiceEngine] voice_connection stats updated\n";
            AssertEqual(0, SmartWatchdog.CountRecentVoiceFailuresInLogText(freshNormalHangupLog, now, TimeSpan.FromMinutes(2)),
                "Fresh voluntary hangup lines must not be counted as failures");

            string oldFailureLog =
                "[2026-12-08 13:48:00.000] [warn]  [RTCConnection(1, default)] ICE failed\n" +
                "[2026-12-08 13:48:10.000] [warn]  [RTCConnection(1, default)] NO_ROUTE\n";
            AssertEqual(0, SmartWatchdog.CountRecentVoiceFailuresInLogText(oldFailureLog, now, TimeSpan.FromMinutes(2)),
                "Failures older than maxAge must be ignored");

            string freshRealFailures =
                "[2026-12-08 13:57:10.100] [warn]  [RTCConnection(1, default)] ICE_CHECKING => RTC_DISCONNECTED\n" +
                "[2026-12-08 13:57:10.200] [warn]  [RTCConnection(1, default)] ICE failed\n" +
                "[2026-12-08 13:57:10.500] [warn]  [RTCConnection(2, stream)] RTC_CONNECTING => NO_ROUTE\n" +
                "[2026-12-08 13:57:25.100] [warn]  [RTCConnection(1, default)] NO_ROUTE\n";
            AssertEqual(2, SmartWatchdog.CountRecentVoiceFailuresInLogText(freshRealFailures, now, TimeSpan.FromMinutes(2)),
                "Burst within 5s deduplicates to 1, separate failure 15s later counts as 2");

            string healthyGatewayLog =
                "[2026-12-08 13:57:30.000] [info]  [GatewaySocket] Connected to gateway via WebSocket connection\n" +
                "[2026-12-08 13:57:35.000] [info]  [RTCConnection] RTC_CONNECTED => RTC_DISCONNECTED\n";
            AssertTrue(string.IsNullOrEmpty(SmartWatchdog.FindRecentDiscordErrorInLogText(healthyGatewayLog, now, TimeSpan.FromMinutes(10))),
                "Normal gateway and disconnect log words must not count as errors");

            string staleErrorLog =
                "[2026-12-08 13:38:00.000] [error] ERR_CONNECTION_RESET while connecting\n";
            AssertTrue(string.IsNullOrEmpty(SmartWatchdog.FindRecentDiscordErrorInLogText(staleErrorLog, now, TimeSpan.FromMinutes(10))),
                "Stale ERR_CONNECTION_RESET outside 10m window must be ignored");

            string freshErrorLog =
                "[2026-12-08 13:57:30.000] [error] ERR_CONNECTION_RESET while connecting\n";
            AssertEqual("ERR_CONNECTION_RESET", SmartWatchdog.FindRecentDiscordErrorInLogText(freshErrorLog, now, TimeSpan.FromMinutes(10)),
                "Fresh ERR_CONNECTION_RESET inside window must be detected");
        }

        static void TestDynamicAccentAppIcons()
        {
            System.Drawing.Color orange = System.Drawing.Color.FromArgb(249, 115, 22);
            System.Drawing.Color green = System.Drawing.Color.FromArgb(34, 197, 94);
            System.Drawing.Color blue = System.Drawing.Color.FromArgb(14, 165, 233);

            int sx = (int)(64 * 0.76f);
            int sy = (int)(64 * 0.45f);

            using (System.Drawing.Bitmap bmpOrange = AppIcons.GetBrandBitmap(64, null, orange))
            using (System.Drawing.Bitmap bmpGreen = AppIcons.GetBrandBitmap(64, null, green))
            using (System.Drawing.Bitmap bmpBlue = AppIcons.GetBrandBitmap(64, null, blue))
            {
                System.Drawing.Color pxO = bmpOrange.GetPixel(sx, sy);
                System.Drawing.Color pxG = bmpGreen.GetPixel(sx, sy);
                System.Drawing.Color pxB = bmpBlue.GetPixel(sx, sy);

                AssertTrue(pxO.R > pxO.B + 80, "Orange accent tints shield red-dominant");
                AssertTrue(pxG.G > pxG.R + 40 && pxG.G > pxG.B + 40, "Green accent tints shield green-dominant");
                AssertTrue(pxB.B > pxB.R + 80, "Blue accent tints shield blue-dominant");
            }

            System.Drawing.Icon appIco = AppIcons.GetAppIcon(orange);
            System.Drawing.Icon trayIco = AppIcons.GetTrayIcon(TrayIconState.Stopped, orange);
            AssertTrue(appIco != null && appIco.Width > 0, "Dynamic AppIcon created");
            AssertTrue(trayIco != null && trayIco.Width > 0, "Dynamic TrayIcon created");
        }
    }
}
