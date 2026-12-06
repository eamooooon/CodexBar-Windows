import Foundation

/// Per-session Codex usage for CLI consumers (the Windows detail panel).
package enum CodexLocalUsageReport {
    package static func load(historyDays: Int, forceRefresh: Bool) throws -> CodexLocalProjectUsageSnapshot {
        let snapshot = try CodexLocalProjectUsageIndexer.loadSnapshot(historyDays: historyDays, forceRefresh: forceRefresh)
        // Snapshots persisted before session points carried a model split are rebuilt once.
        let missingModels = snapshot.sessions.contains { session in
            session.daily.contains { point in point.models?.contains { $0.inputTokens == nil } ?? true }
        }
        guard !forceRefresh, missingModels else { return snapshot }
        return try CodexLocalProjectUsageIndexer.loadSnapshot(historyDays: historyDays, forceRefresh: true)
    }
}
