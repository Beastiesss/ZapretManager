using System;
using System.Collections.Generic;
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
            AssertTrue(r1.Start >= 49200 && r1.Start <= 64900, "r1 start in range");
            AssertEqual(99, r1.End - r1.Start, "r1 span");
            AssertTrue(NetworkProbe.HasEnoughFreePorts(r1.Start, r1.End, 16), "r1 free");

            var r2 = NetworkProbe.FindFreePortRange(100, r1.Start, 16, excludeStart: r1.Start);
            AssertTrue(r2.Start != r1.Start, "r2 excludes r1");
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
            AssertTrue(filter.StartsWith("!((tcp", StringComparison.Ordinal), "exclusion filter starts with negated tcp group");
            AssertTrue(filter.Contains(Zapret.IsolatedPortPoolStart.ToString()), "filter contains pool start");
            AssertTrue(filter.Contains(Zapret.IsolatedPortPoolEnd.ToString()), "filter contains pool end");

            var range = NetworkProbe.FindFreePortRange(100, 59000, 16);
            AssertTrue(range.Start >= Zapret.IsolatedPortPoolStart && range.End <= Zapret.IsolatedPortPoolEnd,
                "FindFreePortRange stays inside excluded test pool when preferredStart=59000");
        }
    }
}
