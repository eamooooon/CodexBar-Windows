import CodexBarCore
import Commander
import Foundation

extension CodexBarCLI {
    /// Emits the local Codex project/session usage index (per-session daily tokens and estimated cost).
    static func runLocalUsage(_ values: ParsedValues) async {
        let output = CLIOutputPreferences.from(values: values)
        let days = values.options["days"]?.last.flatMap(Int.init) ?? 30
        let forceRefresh = values.flags.contains("refresh")
        do {
            let snapshot = try await Task.detached(priority: .userInitiated) {
                try CodexLocalUsageReport.load(historyDays: max(1, min(365, days)), forceRefresh: forceRefresh)
            }.value
            switch output.format {
            case .json:
                Self.printJSON(snapshot, pretty: output.pretty)
            case .text:
                print("Codex local usage (\(snapshot.historyDays) days): \(snapshot.sessions.count) sessions")
                for session in snapshot.sessions.prefix(20) {
                    let tokens = session.totals.totalTokens.map(UsageFormatter.tokenCountString) ?? "—"
                    let cost = session.estimatedCostUSD.map { UsageFormatter.currencyString($0, currencyCode: "USD") }
                        ?? "—"
                    print("\(session.displayTitle): \(cost) · \(tokens) tokens")
                }
            }
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .provider)
        }
        Self.exit(code: .success, output: output, kind: .provider)
    }
}

struct LocalUsageOptions: CommanderParsable {
    @OptionGroup
    var common: CLICommonOptions

    @Option(name: .long("days"), help: "History window in days (1...365, default 30)")
    var days: String?

    @Flag(name: .long("refresh"), help: "Rescan session logs instead of using the cached index")
    var refresh: Bool = false
}
