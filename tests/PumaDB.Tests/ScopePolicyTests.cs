using NUnit.Framework;
using PumaDB.Configuration;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class ScopePolicyTests
{
    [TestCase(JournalMode.Delete)]
    [TestCase(JournalMode.Persist)]
    [TestCase(JournalMode.Off)]
    [TestCase(JournalMode.Memory)]
    [TestCase(JournalMode.Truncate)]
    public void PersistentRollbackModesReceiveStableUnsupportedDiagnostic(JournalMode mode)
    {
        var decision = ScopePolicy.PersistentJournal(mode);
        Assert.That(decision.Retained, Is.False);
        Assert.That(decision.Code, Is.EqualTo(ResultCode.Error));
        Assert.That(decision.DiagnosticId, Is.EqualTo("PUMA_JOURNAL_MODE_UNSUPPORTED"));
        Assert.That(decision.Reason, Does.Contain("checkpoint"));
        Assert.That(Assert.Throws<EngineException>(decision.ThrowIfExcluded)!.Code, Is.EqualTo(ResultCode.Error));
    }

    [TestCase(SynchronousMode.Off)]
    [TestCase(SynchronousMode.Extra)]
    public void UnsupportedSynchronizationIsNeverSilentlySubstituted(SynchronousMode mode)
    {
        var decision = ScopePolicy.PersistentSynchronous(mode);
        Assert.That(decision.DiagnosticId, Is.EqualTo("PUMA_SYNCHRONOUS_UNSUPPORTED"));
        Assert.That(Assert.Throws<EngineException>(() => ScopePolicy.GetDurability(mode))!.Code, Is.EqualTo(ResultCode.Error));
    }

    [Test]
    public void WalNormalAndFullHaveExplicitTypedMappings()
    {
        Assert.That(ScopePolicy.PersistentJournal(JournalMode.Wal).Retained, Is.True);
        Assert.That(ScopePolicy.GetDurability(SynchronousMode.Normal), Is.EqualTo(Durability.Normal));
        Assert.That(ScopePolicy.GetDurability(SynchronousMode.Full), Is.EqualTo(Durability.Full));
        Assert.That(new PagerOptions().Durability, Is.EqualTo(Durability.Full));
        Assert.That(Enum.IsDefined(CheckpointMode.Truncate), Is.True);
    }

    [TestCase(EngineFeature.NativeExtensions, "PUMA_NATIVE_ABI_EXCLUDED")]
    [TestCase(EngineFeature.NativePointerApi, "PUMA_NATIVE_ABI_EXCLUDED")]
    [TestCase(EngineFeature.SharedCache, "PUMA_SHARED_CACHE_EXCLUDED")]
    [TestCase(EngineFeature.ReadUncommitted, "PUMA_SHARED_CACHE_EXCLUDED")]
    [TestCase(EngineFeature.DoubleQuotedStrings, "PUMA_LEGACY_FEATURE_EXCLUDED")]
    [TestCase(EngineFeature.LegacyAlter, "PUMA_LEGACY_FEATURE_EXCLUDED")]
    [TestCase(EngineFeature.LegacySchema, "PUMA_LEGACY_FEATURE_EXCLUDED")]
    [TestCase(EngineFeature.Fts3PublicAlias, "PUMA_FTS3_ALIAS_EXCLUDED")]
    [TestCase(EngineFeature.HotJournalRecovery, "PUMA_ROLLBACK_RECOVERY_EXCLUDED")]
    [TestCase(EngineFeature.SessionChangesets, "PUMA_OPTIONAL_FEATURE_EXCLUDED")]
    public void ExcludedFeatureDiagnosticsDescribeTheActualScopeReason(EngineFeature feature, string id)
    {
        var decision = ScopePolicy.Feature(feature);
        Assert.That(decision.Retained, Is.False);
        Assert.That(decision.DiagnosticId, Is.EqualTo(id));
        Assert.That(decision.Reason, Is.Not.Empty);
        Assert.That(Assert.Throws<EngineException>(decision.ThrowIfExcluded)!.Message, Does.StartWith(id));
    }

    [Test]
    public void AllKnownFeaturesHaveDeliberateClassificationAndRuntimeOffIsRetained()
    {
        foreach (var feature in Enum.GetValues<EngineFeature>())
            Assert.That(ScopePolicy.Feature(feature).Code, Is.AnyOf(ResultCode.Ok, ResultCode.Error), feature.ToString());
        foreach (var feature in new[] { EngineFeature.ForeignKeys, EngineFeature.RecursiveTriggers, EngineFeature.AutoVacuum, EngineFeature.MappedReads,
                     EngineFeature.QueryPlannerStability, EngineFeature.WorkerThreads, EngineFeature.Fts4, EngineFeature.Fts5, EngineFeature.RTree, EngineFeature.AdvancedMath, EngineFeature.Percentile })
        {
            Assert.That(ScopePolicy.Feature(feature).Retained, Is.True);
            Assert.That(ScopePolicy.Feature(feature).Reason, Does.Contain("does not imply"));
        }
    }

    [Test]
    public void ImplementedPlatformScopeAndUnknownConfigurationAreDistinct()
    {
        Assert.That(ScopePolicy.Platform(DevelopmentPlatform.MacOS).Retained, Is.True);
        Assert.That(ScopePolicy.Platform(DevelopmentPlatform.Linux).Retained, Is.True);
        Assert.That(ScopePolicy.Platform(DevelopmentPlatform.Windows).Retained, Is.True);
        Assert.That(ScopePolicy.PersistentJournal((JournalMode)999).Code, Is.EqualTo(ResultCode.Misuse));
        Assert.That(ScopePolicy.PersistentSynchronous((SynchronousMode)999).Code, Is.EqualTo(ResultCode.Misuse));
        Assert.That(ScopePolicy.Feature((EngineFeature)999).Code, Is.EqualTo(ResultCode.Misuse));
    }
}
