# M18 final correctness and platform exclusions

Full Debug and Release suites; each Release test assembly loads its host’s frozen final engine. Production source hashes match the macOS candidate on every host. No new failing test is converted to an exclusion.

| Platform | Debug passed | Release passed | Not executed per configuration |
| --- | ---: | ---: | ---: |
| macos | 17,942 | 17,942 | 203 |
| windows | 17,927 | 17,927 | 218 |
| linux | 17,945 | 17,945 | 200 |

Each host also passes the core JIT, trimmed and NativeAOT package smokes and a separate JIT async package consumer. Package engine hashes match the tested and benchmarked final assemblies. This does not qualify the async facade for NativeAOT. No package is published.

TRX counts include three explicit performance-diagnostic tests that the console summary omits from its skipped total. All hosts retain the same 18,145-identity correctness inventory.

All 188 parity exclusions remain the existing audited unsupported-feature list in [SkippedTests.md](../../tests/PumaDB.SqliteParityTests/SkippedTests.md). Full identities, including the parity list, are retained in the machine receipt (`docs/testing/results/m18/final-validation.json`) and compressed TRXs.

The following engine exclusions differ by platform. Their full names are explicit; the table does not merge them into a passing count.

| Platform | Engine test | Reason |
| --- | --- | --- |
| macos | DeadmanInitializationInvalidatesAnOrphanedMappedHeader | Win32 adapter semantics. |
| macos | DefaultVfsAndTemporaryPagersUseWindowsAndCleanUp | Win32 adapter semantics. |
| macos | FixedAbiCarriesLargeFileOffsetsAndInodeIdentity | Linux adapter qualification. |
| macos | IndependentWin32ProcessLocksConflictAndRecoverAfterTermination("exclusive",Exclusive) | Win32 adapter semantics. |
| macos | IndependentWin32ProcessLocksConflictAndRecoverAfterTermination("shared",Shared) | Win32 adapter semantics. |
| macos | LongUnicodePathsAndReadOnlyHandlesWork | Win32 adapter semantics. |
| macos | LongUnicodeSymlinkUsesCanonicalWalSidecarsAndReopens(Full) | Linux adapter qualification. |
| macos | LongUnicodeSymlinkUsesCanonicalWalSidecarsAndReopens(Normal) | Linux adapter qualification. |
| macos | MeasureAppendUndoAndExistingFlushBoundary | Serial pending-posting feasibility experiment, separate from SQL/native acceptance |
| macos | MeasureResidentAndSpilledMissesIncludingBuildCost | Serial performance experiment; not a correctness-suite timer |
| macos | MeasureStaticAndDynamicPrograms | Measures optional dynamic compilation separately from production and cold query controls. |
| macos | NativeWriterAndManagedReaderShareWalSnapshots(Full) | Win32 adapter semantics. |
| macos | NativeWriterAndManagedReaderShareWalSnapshots(Normal) | Win32 adapter semantics. |
| macos | OpenHandlesPreventDeletionAndReplacementAndIdentityQueriesPreserveLocks | Win32 adapter semantics. |
| macos | UnalignedViewsCrossAllocationGranularityAndRemainValidAcrossGrowth | Win32 adapter semantics. |
| windows | AutocommitPrivateWriterRejectsReplacementBeforeWalWrites(Full) | POSIX adapter test. |
| windows | AutocommitPrivateWriterRejectsReplacementBeforeWalWrites(Normal) | POSIX adapter test. |
| windows | ClosingAnyManagedDescriptorPreservesOtherOwnersPosixLocks | Native POSIX lock interoperability fixture. |
| windows | ClosingHardLinkDescriptorCannotDropOriginalNamesLock | Native POSIX lock interoperability fixture. |
| windows | ConcurrentOpenCloseDoesNotReleaseTheSurvivingOwnersLock | Native POSIX lock interoperability fixture. |
| windows | DatabaseRangeKindReuseStillChangesTheKernelLockOnDowngrade | Native POSIX lock interoperability fixture. |
| windows | DatabaseSharedOwnerReusePreservesNativeLocksAndDeferredCloses | Native POSIX lock interoperability fixture. |
| windows | FixedAbiCarriesLargeFileOffsetsAndInodeIdentity | Linux adapter qualification. |
| windows | FragmentedReconciliationPreservesEveryNativeByteAndDeferredOwner(20) | Native POSIX lock interoperability fixture. |
| windows | FragmentedReconciliationPreservesEveryNativeByteAndDeferredOwner(4) | Native POSIX lock interoperability fixture. |
| windows | GenericPendingByteCannotReuseAnotherReadersDatabaseProof | Native POSIX lock interoperability fixture. |
| windows | IdentityTracksUnlinkAndReplacementWithoutReopeningTheInode | POSIX adapter test. |
| windows | LongUnicodeSymlinkUsesCanonicalWalSidecarsAndReopens(Full) | Linux adapter qualification. |
| windows | LongUnicodeSymlinkUsesCanonicalWalSidecarsAndReopens(Normal) | Linux adapter qualification. |
| windows | ManagedVfsObservesNativeProcessLocksAndTheirRelease("exclusive",Exclusive) | Native POSIX lock interoperability fixture. |
| windows | ManagedVfsObservesNativeProcessLocksAndTheirRelease("shared",Shared) | Native POSIX lock interoperability fixture. |
| windows | MappedPublicationIsVisibleToAnotherProcess | Native POSIX lock interoperability fixture. |
| windows | MeasureAppendUndoAndExistingFlushBoundary | Serial pending-posting feasibility experiment, separate from SQL/native acceptance |
| windows | MeasureResidentAndSpilledMissesIncludingBuildCost | Serial performance experiment; not a correctness-suite timer |
| windows | MeasureStaticAndDynamicPrograms | Measures optional dynamic compilation separately from production and cold query controls. |
| windows | MovedDatabaseRejectsWritesAndCheckpointsAndPreservesReplacementCompanionsOnClose | POSIX adapter test. |
| windows | MovedTemporaryFileDoesNotDeleteAReplacementOnDisposal | POSIX adapter test. |
| windows | NativeFileAndDirectoryPermissionFailuresMapToCantOpen | Native POSIX lock interoperability fixture. |
| windows | NativeUnlockPreservesPartialOverlapsAndAdjacentOwners | Native POSIX lock interoperability fixture. |
| windows | NativeWriterCanReplaceStaleReadonlyShmWhileManagedPrivateSnapshotRemainsReadable | Local POSIX permission/interop test. |
| windows | OpenResolvesSymbolicLinksBeforeChoosingSidecarPaths | Native POSIX lock interoperability fixture. |
| windows | PrivateSqlWritesStillRejectAMovedDatabaseBeforeCommitPublication | POSIX adapter test. |
| windows | ReusedExclusiveRangeStillPerformsPartialDowngradeAndUpgrade | Native POSIX lock interoperability fixture. |
| windows | ReusedSharedRangesRemainLockedUntilTheirLastOwnerReleases | Native POSIX lock interoperability fixture. |
| windows | UnicodeIdentityChecksRemainLiveAndAllocateNoPerCallBuffers | POSIX adapter test. |
| linux | DeadmanInitializationInvalidatesAnOrphanedMappedHeader | Win32 adapter semantics. |
| linux | DefaultVfsAndTemporaryPagersUseWindowsAndCleanUp | Win32 adapter semantics. |
| linux | IndependentWin32ProcessLocksConflictAndRecoverAfterTermination("exclusive",Exclusive) | Win32 adapter semantics. |
| linux | IndependentWin32ProcessLocksConflictAndRecoverAfterTermination("shared",Shared) | Win32 adapter semantics. |
| linux | LongUnicodePathsAndReadOnlyHandlesWork | Win32 adapter semantics. |
| linux | MeasureAppendUndoAndExistingFlushBoundary | Serial pending-posting feasibility experiment, separate from SQL/native acceptance |
| linux | MeasureResidentAndSpilledMissesIncludingBuildCost | Serial performance experiment; not a correctness-suite timer |
| linux | MeasureStaticAndDynamicPrograms | Measures optional dynamic compilation separately from production and cold query controls. |
| linux | NativeWriterAndManagedReaderShareWalSnapshots(Full) | Win32 adapter semantics. |
| linux | NativeWriterAndManagedReaderShareWalSnapshots(Normal) | Win32 adapter semantics. |
| linux | OpenHandlesPreventDeletionAndReplacementAndIdentityQueriesPreserveLocks | Win32 adapter semantics. |
| linux | UnalignedViewsCrossAllocationGranularityAndRemainValidAcrossGrowth | Win32 adapter semantics. |
