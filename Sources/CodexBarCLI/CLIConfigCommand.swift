import CodexBarCore
import Commander
import Foundation

extension CodexBarCLI {
    static func runConfig(path: [String], values: ParsedValues) {
        switch path {
        case ["config", "preferences", "export"]:
            self.runConfigPreferences(values, importing: false)
        case ["config", "preferences", "import"]:
            self.runConfigPreferences(values, importing: true)
        case ["config", "validate"]:
            self.runConfigValidate(values)
        case ["config", "dump"]:
            self.runConfigDump(values)
        case ["config", "providers"]:
            self.runConfigProviders(values)
        case ["config", "catalog"]:
            self.runConfigCatalog(values)
        case ["config", "enable"]:
            self.runConfigSetProviderEnabled(values, enabled: true)
        case ["config", "disable"]:
            self.runConfigSetProviderEnabled(values, enabled: false)
        case ["config", "set-api-key"]:
            self.runConfigSetAPIKey(values)
        case ["config", "set-cookie"]:
            self.runConfigSetCookie(values)
        case ["config", "set-accent"]:
            self.runConfigSetAccent(values)
        default:
            self.exit(
                code: .failure,
                message: "Unknown command",
                output: CLIOutputPreferences.from(values: values),
                kind: .args)
        }
    }

    static func runConfigValidate(_ values: ParsedValues) {
        let output = CLIOutputPreferences.from(values: values)
        let config = Self.loadConfig(output: output)
        let issues = CodexBarConfigValidator.validate(config)
        let hasErrors = issues.contains(where: { $0.severity == .error })

        switch output.format {
        case .text:
            if issues.isEmpty {
                print("Config: OK")
            } else {
                for issue in issues {
                    let provider = issue.provider?.rawValue ?? "config"
                    let field = issue.field ?? ""
                    let prefix = "[\(issue.severity.rawValue.uppercased())]"
                    let suffix = field.isEmpty ? "" : " (\(field))"
                    print("\(prefix) \(provider)\(suffix): \(issue.message)")
                }
            }
        case .json:
            Self.printJSON(issues, pretty: output.pretty)
        }

        Self.exit(code: hasErrors ? .failure : .success, output: output, kind: .config)
    }

    static func runConfigDump(_ values: ParsedValues) {
        let output = CLIOutputPreferences.from(values: values)
        let showSecrets = values.flags.contains("showSecrets")
        let config = Self.loadConfig(output: output).sanitizedForDump(showSecrets: showSecrets)
        do {
            let data = try config.encodedData(pretty: output.pretty)
            FileHandle.standardOutput.write(data)
            FileHandle.standardOutput.write(Data("\n".utf8))
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .config)
        }
        Self.exit(code: .success, output: output, kind: .config)
    }

    static func runConfigProviders(_ values: ParsedValues) {
        let output = CLIOutputPreferences.from(values: values)
        let config = Self.loadConfig(output: output)
        let results = Self.configProviderStatuses(config)

        switch output.format {
        case .text:
            for result in results {
                let state = result.enabled ? "enabled" : "disabled"
                let marker = result.defaultEnabled ? " default" : ""
                print("\(result.provider): \(state)\(marker) (\(result.displayName))")
            }
        case .json:
            Self.printJSON(results, pretty: output.pretty)
        }

        Self.exit(code: .success, output: output, kind: .config)
    }

    static func runConfigCatalog(_ values: ParsedValues) {
        let output = CLIOutputPreferences.from(values: values)
        let config = Self.loadConfig(output: output)
        let entries = Self.configProviderCatalog(config)

        switch output.format {
        case .text:
            for entry in entries {
                let state = entry.enabled ? "enabled" : "disabled"
                print("\(entry.provider): \(state) \(entry.color) (\(entry.displayName))")
            }
        case .json:
            Self.printJSON(entries, pretty: output.pretty)
        }

        Self.exit(code: .success, output: output, kind: .config)
    }

    static func configProviderCatalog(_ config: CodexBarConfig) -> [ConfigProviderCatalogEntry] {
        config.normalized().providers.compactMap { providerConfig in
            guard let provider = providerConfig.id.firstPartyProvider else { return nil }
            let descriptor = ProviderDescriptorRegistry.descriptor(for: provider)
            let meta = descriptor.metadata
            let apiKey = providerConfig.apiKey?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            let web = Self.webSourceSupport(provider: provider, config: config)
            let accentOverride = providerConfig.accentColor.flatMap { ProviderColor(hexString: $0) }
            return ConfigProviderCatalogEntry(
                provider: provider.rawValue,
                cliName: meta.cliName,
                displayName: meta.displayName,
                shortDisplayName: meta.shortDisplayName,
                enabled: providerConfig.enabled ?? meta.defaultEnabled,
                defaultEnabled: meta.defaultEnabled,
                color: (accentOverride ?? descriptor.branding.color).hexString,
                defaultColor: descriptor.branding.color.hexString,
                accentColorOverridden: accentOverride != nil,
                progressUsesBrandColor: descriptor.branding.progressColorStyle == .brand,
                iconResourceName: descriptor.branding.iconResourceName,
                sessionLabel: meta.sessionLabel,
                weeklyLabel: meta.weeklyLabel,
                opusLabel: meta.opusLabel,
                supportsOpus: meta.supportsOpus,
                supportsCredits: meta.supportsCredits,
                supportsTokenCost: descriptor.tokenCost.supportsTokenCost,
                supportsAPIKey: ProviderConfigEnvironment.supportsAPIKeyOverride(for: provider),
                apiKeyConfigured: !apiKey.isEmpty,
                webSourceBlocked: web.blocked,
                manualCookieSupported: web.manualCookieUnlocks,
                manualCookieConfigured: providerConfig.cookieSource == .manual &&
                    CookieHeaderNormalizer.normalize(providerConfig.cookieHeader) != nil,
                usesAccountFallback: meta.usesAccountFallback,
                dashboardURL: meta.dashboardURL,
                subscriptionDashboardURL: meta.subscriptionDashboardURL,
                statusPageURL: meta.statusPageURL,
                statusLinkURL: meta.statusLinkURL,
                changelogURL: meta.changelogURL)
        }
    }

    static func runConfigSetProviderEnabled(_ values: ParsedValues, enabled: Bool) {
        let output = CLIOutputPreferences.from(values: values)
        guard let rawProvider = values.options["provider"]?.last,
              let provider = ProviderDescriptorRegistry.cliNameMap[rawProvider.lowercased()]
        else {
            Self.exit(
                code: .failure,
                message: "Unknown or missing provider. Use --provider <name>.",
                output: output,
                kind: .args)
        }

        let store = CodexBarConfigStore()
        var config = Self.loadConfig(output: output)
        config = Self.configSettingProviderEnabled(config, provider: provider, enabled: enabled)

        do {
            try store.save(config)
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .config)
        }

        let metadata = ProviderDescriptorRegistry.descriptor(for: provider).metadata
        let result = ConfigProviderToggleResult(
            provider: provider.rawValue,
            displayName: metadata.displayName,
            enabled: enabled,
            configPath: store.fileURL.path)

        switch output.format {
        case .text:
            let state = enabled ? "enabled" : "disabled"
            print("Config: \(state) \(metadata.displayName)")
        case .json:
            Self.printJSON(result, pretty: output.pretty)
        }

        Self.exit(code: .success, output: output, kind: .config)
    }

    static func unsupportedAPIKeyErrorMessage(for provider: UsageProvider, rawProvider: String) -> String {
        // Provider-specific by design: Codex users are redirected to the separate OpenAI Platform provider ID.
        if provider == .codex {
            "\(rawProvider) does not support config API keys. For OpenAI Platform API keys, use '--provider openai'."
        } else {
            "\(rawProvider) does not support config API keys."
        }
    }

    static func runConfigSetAPIKey(_ values: ParsedValues) {
        let output = CLIOutputPreferences.from(values: values)

        guard let rawProvider = values.options["provider"]?.last,
              let provider = ProviderDescriptorRegistry.cliNameMap[rawProvider.lowercased()]
        else {
            Self.exit(
                code: .failure,
                message: "Unknown or missing provider. Use --provider <name>.",
                output: output,
                kind: .args)
        }
        guard ProviderConfigEnvironment.supportsAPIKeyOverride(for: provider) else {
            Self.exit(
                code: .failure,
                message: Self.unsupportedAPIKeyErrorMessage(for: provider, rawProvider: rawProvider),
                output: output,
                kind: .args)
        }

        let apiKey: String
        do {
            apiKey = try Self.resolveConfigAPIKeyInput(
                apiKey: values.options["apiKey"]?.last,
                readFromStdin: values.flags.contains("stdin"))
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .args)
        }

        let enableProvider = !values.flags.contains("noEnable")
        let store = CodexBarConfigStore()
        var config = Self.loadConfig(output: output)
        let accountOptions: ConfigAPIKeyAccountOptions?
        do {
            accountOptions = try Self.resolveConfigAPIKeyAccountOptions(
                provider: provider,
                label: values.options["label"]?.last,
                usageScope: values.options["usageScope"]?.last,
                organizationID: values.options["organizationId"]?.last,
                workspaceID: values.options["workspaceId"]?.last)
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .args)
        }
        config = Self.configSettingAPIKey(
            config,
            provider: provider,
            apiKey: apiKey,
            enableProvider: enableProvider,
            accountOptions: accountOptions)

        do {
            try store.save(config)
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .config)
        }

        let result = ConfigSetAPIKeyResult(
            provider: provider.rawValue,
            enabled: config.providerConfig(for: provider.instanceID)?.enabled ?? false,
            configPath: store.fileURL.path)

        switch output.format {
        case .text:
            let name = ProviderDescriptorRegistry.descriptor(for: provider).metadata.displayName
            let suffix = result.enabled ? " and enabled" : ""
            let action = accountOptions == nil ? "stored API key" : "stored team token account"
            print("Config: \(action) for \(name)\(suffix)")
        case .json:
            Self.printJSON(result, pretty: output.pretty)
        }

        Self.exit(code: .success, output: output, kind: .config)
    }

    /// Stores a manual cookie header (cookie source "Manual"), the credential path for web providers on
    /// platforms without browser cookie import.
    static func runConfigSetCookie(_ values: ParsedValues) {
        let output = CLIOutputPreferences.from(values: values)
        guard let rawProvider = values.options["provider"]?.last,
              let provider = ProviderDescriptorRegistry.cliNameMap[rawProvider.lowercased()]
        else {
            Self.exit(
                code: .failure,
                message: "Unknown or missing provider. Use --provider <name>.",
                output: output,
                kind: .args)
        }
        let rawHeader: String? = if values.flags.contains("stdin") {
            String(data: FileHandle.standardInput.readDataToEndOfFile(), encoding: .utf8)
        } else {
            values.options["cookieHeader"]?.last
        }
        guard let header = CookieHeaderNormalizer.normalize(rawHeader) else {
            Self.exit(
                code: .failure,
                message: "Missing cookie header. Pass --cookie-header <header> or pipe it with --stdin.",
                output: output,
                kind: .args)
        }

        let store = CodexBarConfigStore()
        var config = Self.loadConfig(output: output).normalized()
        var providerConfig = config.providerConfig(for: provider.instanceID) ?? ProviderConfig(id: provider.instanceID)
        providerConfig.cookieSource = .manual
        providerConfig.cookieHeader = header
        if !values.flags.contains("noEnable") {
            providerConfig.enabled = true
        }
        config.setProviderConfig(providerConfig)
        do {
            try store.save(config)
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .config)
        }

        let result = ConfigSetAPIKeyResult(
            provider: provider.rawValue,
            enabled: providerConfig.enabled ?? false,
            configPath: store.fileURL.path)
        switch output.format {
        case .text:
            print("Config: stored cookie header for \(provider.rawValue)")
        case .json:
            Self.printJSON(result, pretty: output.pretty)
        }
        Self.exit(code: .success, output: output, kind: .config)
    }

    /// Sets or clears a provider's accent color override (`providers[].accentColor`, same as the Mac Settings
    /// accent field). Clearing restores the shipped brand color.
    static func runConfigSetAccent(_ values: ParsedValues) {
        let output = CLIOutputPreferences.from(values: values)
        guard let rawProvider = values.options["provider"]?.last,
              let provider = ProviderDescriptorRegistry.cliNameMap[rawProvider.lowercased()]
        else {
            Self.exit(
                code: .failure,
                message: "Unknown or missing provider. Use --provider <name>.",
                output: output,
                kind: .args)
        }
        let reset = values.flags.contains("reset")
        let color = values.options["color"]?.last.flatMap { ProviderColor(hexString: $0) }
        guard reset || color != nil else {
            Self.exit(
                code: .failure,
                message: "Pass --color #RRGGBB or --reset.",
                output: output,
                kind: .args)
        }

        let store = CodexBarConfigStore()
        var config = Self.loadConfig(output: output).normalized()
        var providerConfig = config.providerConfig(for: provider.instanceID) ?? ProviderConfig(id: provider.instanceID)
        providerConfig.accentColor = reset ? nil : color?.hexString
        config.setProviderConfig(providerConfig)
        do {
            try store.save(config)
        } catch {
            Self.exit(code: .failure, message: error.localizedDescription, output: output, kind: .config)
        }

        let resolved = (reset ? nil : color) ?? ProviderDescriptorRegistry.descriptor(for: provider).branding.color
        switch output.format {
        case .text:
            print("Config: \(provider.rawValue) accent \(resolved.hexString)\(reset ? " (default)" : "")")
        case .json:
            Self.printJSON(
                ConfigSetAccentResult(provider: provider.rawValue, color: resolved.hexString, overridden: !reset),
                pretty: output.pretty)
        }
        Self.exit(code: .success, output: output, kind: .config)
    }

    /// Whether web sources are blocked on this platform for the current config, and whether a manual
    /// cookie header would unblock them (`browserSupportExemption` with cookie source Manual).
    static func webSourceSupport(
        provider: UsageProvider,
        config: CodexBarConfig) -> (blocked: Bool, manualCookieUnlocks: Bool)
    {
        #if os(macOS)
        return (false, false)
        #else
        func requiresWeb(_ config: CodexBarConfig) -> Bool {
            guard let context = try? TokenAccountCLIContext(
                selection: TokenAccountCLISelection(label: nil, index: nil, allAccounts: false),
                config: config,
                verbose: false)
            else { return false }
            let mode = context.effectiveSourceMode(
                base: context.preferredSourceMode(for: provider),
                provider: provider,
                account: nil)
            return Self.sourceModeRequiresWebSupport(
                mode,
                provider: provider,
                environment: context.environment(
                    base: ProcessInfo.processInfo.environment,
                    provider: provider,
                    account: nil),
                settings: context.settingsSnapshot(for: provider, account: nil))
        }
        let blocked = requiresWeb(config)
        var manual = config.normalized()
        var providerConfig = manual.providerConfig(for: provider.instanceID) ?? ProviderConfig(id: provider.instanceID)
        providerConfig.cookieSource = .manual
        providerConfig.cookieHeader = "codexbar_probe=1"
        manual.setProviderConfig(providerConfig)
        let manualUnblocks = !requiresWeb(manual)
        let usesManual = config.providerConfig(for: provider.instanceID)?.cookieSource == .manual
        return (blocked, (blocked || usesManual) && manualUnblocks)
        #endif
    }

    static func resolveConfigAPIKeyInput(apiKey: String?, readFromStdin: Bool) throws -> String {
        if apiKey != nil, readFromStdin {
            throw CLIArgumentError("Use either --api-key or --stdin, not both.")
        }

        let raw: String? = if readFromStdin {
            String(data: FileHandle.standardInput.readDataToEndOfFile(), encoding: .utf8)
        } else {
            apiKey
        }

        guard let value = SettingsValue.cleaned(raw) else {
            throw CLIArgumentError("Missing API key. Pass --api-key <key> or pipe it with --stdin.")
        }
        return value
    }

    static func configSettingAPIKey(
        _ config: CodexBarConfig,
        provider: UsageProvider,
        apiKey: String,
        enableProvider: Bool,
        accountOptions: ConfigAPIKeyAccountOptions? = nil) -> CodexBarConfig
    {
        var updated = config.normalized()
        var providerConfig = updated.providerConfig(for: provider.instanceID) ?? ProviderConfig(id: provider.instanceID)
        if let accountOptions {
            let existing = providerConfig.tokenAccounts
            let accounts = existing?.accounts ?? []
            let account = ProviderTokenAccount(
                id: UUID(),
                label: accountOptions.label,
                token: apiKey,
                addedAt: Date().timeIntervalSince1970,
                lastUsed: nil,
                usageScope: accountOptions.usageScope.rawValue,
                organizationID: accountOptions.organizationID,
                workspaceID: accountOptions.workspaceID)
            providerConfig.tokenAccounts = ProviderTokenAccountData(
                version: existing?.version ?? 1,
                accounts: accounts + [account],
                activeIndex: accounts.count)
            providerConfig.apiKey = nil
            if enableProvider {
                providerConfig.enabled = true
            }
            updated.setProviderConfig(providerConfig)
            return updated
        }
        providerConfig.apiKey = apiKey
        // Provider-specific by design: legacy Moonshot config binds a newly set key to its existing/default region.
        if provider == .moonshot {
            providerConfig.apiKeyRegion = providerConfig.sanitizedRegion ?? MoonshotRegion.international.rawValue
        }
        if enableProvider {
            providerConfig.enabled = true
        }
        updated.setProviderConfig(providerConfig)
        return updated
    }

    static func resolveConfigAPIKeyAccountOptions(
        provider: UsageProvider,
        label: String?,
        usageScope: String?,
        organizationID: String?,
        workspaceID: String?) throws -> ConfigAPIKeyAccountOptions?
    {
        let cleanedLabel = SettingsValue.cleaned(label)
        let cleanedScope = SettingsValue.cleaned(usageScope)
        let cleanedOrganizationID = try Self.cleanSingleLineConfigValue(
            organizationID,
            fieldName: "organization-id")
        let cleanedWorkspaceID = try Self.cleanSingleLineConfigValue(
            workspaceID,
            fieldName: "workspace-id")
        let hasAccountOptions = cleanedLabel != nil ||
            cleanedScope != nil ||
            cleanedOrganizationID != nil ||
            cleanedWorkspaceID != nil
        guard hasAccountOptions else { return nil }

        // Provider-specific by design: z.ai team tokens alone accept organization, workspace, and usage-scope fields.
        guard provider == .zai else {
            throw CLIArgumentError("Token-account options are only supported for --provider zai.")
        }

        guard cleanedScope?.lowercased() == ZaiUsageScope.team.rawValue else {
            throw CLIArgumentError("Use --usage-scope team for z.ai team accounts, or omit account options.")
        }
        guard let organizationID = cleanedOrganizationID else {
            throw CLIArgumentError("Missing --organization-id for z.ai team usage.")
        }
        guard let workspaceID = cleanedWorkspaceID else {
            throw CLIArgumentError("Missing --workspace-id for z.ai team usage.")
        }

        return ConfigAPIKeyAccountOptions(
            label: cleanedLabel ?? "Team",
            usageScope: .team,
            organizationID: organizationID,
            workspaceID: workspaceID)
    }

    static func configSettingProviderEnabled(
        _ config: CodexBarConfig,
        provider: UsageProvider,
        enabled: Bool) -> CodexBarConfig
    {
        var updated = config.normalized()
        var providerConfig = updated.providerConfig(for: provider.instanceID) ?? ProviderConfig(id: provider.instanceID)
        providerConfig.enabled = enabled
        updated.setProviderConfig(providerConfig)
        return updated
    }

    static func configProviderStatuses(_ config: CodexBarConfig) -> [ConfigProviderStatusResult] {
        let metadata = ProviderDescriptorRegistry.metadata
        var results = config.normalized().providers.map { providerConfig in
            let provider = providerConfig.id.firstPartyProvider
            let meta = provider.flatMap { metadata[$0] }
            let defaultEnabled = meta?.defaultEnabled ?? false
            return ConfigProviderStatusResult(
                provider: providerConfig.id.rawValue,
                displayName: meta?.displayName ?? UserProviderPluginRegistry.plugin(for: providerConfig.id)?
                    .manifest.name ?? providerConfig.id.rawValue,
                enabled: providerConfig.enabled ?? defaultEnabled,
                defaultEnabled: defaultEnabled)
        }
        for entry in config.unavailableProviders {
            results.insert(ConfigProviderStatusResult(
                provider: entry.id,
                displayName: "plugin (not loaded)",
                enabled: entry.enabled,
                defaultEnabled: false), at: min(entry.index, results.count))
        }
        return results
    }

    private static func cleanSingleLineConfigValue(_ raw: String?, fieldName: String) throws -> String? {
        guard let value = SettingsValue.cleaned(raw) else { return nil }
        guard !value.contains(where: \.isNewline) else {
            throw CLIArgumentError("--\(fieldName) must be a single line.")
        }
        return value
    }
}

struct ConfigAPIKeyAccountOptions: Equatable {
    let label: String
    let usageScope: ZaiUsageScope
    let organizationID: String
    let workspaceID: String
}

struct ConfigOptions: CommanderParsable {
    @OptionGroup
    var common: CLICommonOptions
}

struct ConfigDumpOptions: CommanderParsable {
    @OptionGroup
    var common: CLICommonOptions

    @Flag(name: .long("show-secrets"), help: "Include raw un-redacted API keys and tokens in output")
    var showSecrets: Bool = false
}

struct ConfigSetAPIKeyOptions: CommanderParsable {
    @OptionGroup
    var common: CLICommonOptions

    @Option(name: .long("provider"), help: ProviderHelp.optionHelp)
    var provider: String?

    @Option(name: .long("api-key"), help: "API key to store")
    var apiKey: String?

    @Flag(name: .long("stdin"), help: "Read API key from stdin")
    var stdin: Bool = false

    @Flag(name: .long("no-enable"), help: "Store the key without enabling the provider")
    var noEnable: Bool = false

    @Option(name: .long("label"), help: "Token-account label (z.ai team mode)")
    var label: String?

    @Option(name: .long("usage-scope"), help: "Token-account usage scope (z.ai: team)")
    var usageScope: String?

    @Option(name: .long("organization-id"), help: "z.ai BigModel organization ID for team usage")
    var organizationId: String?

    @Option(name: .long("workspace-id"), help: "z.ai BigModel project ID for team usage")
    var workspaceId: String?
}

struct ConfigSetCookieOptions: CommanderParsable {
    @OptionGroup
    var common: CLICommonOptions

    @Option(name: .long("provider"), help: ProviderHelp.optionHelp)
    var provider: String?

    @Option(name: .long("cookie-header"), help: "Cookie header copied from the provider's website")
    var cookieHeader: String?

    @Flag(name: .long("stdin"), help: "Read the cookie header from stdin")
    var stdin: Bool = false

    @Flag(name: .long("no-enable"), help: "Store the cookie without enabling the provider")
    var noEnable: Bool = false
}

struct ConfigSetAccentOptions: CommanderParsable {
    @OptionGroup
    var common: CLICommonOptions

    @Option(name: .long("provider"), help: ProviderHelp.optionHelp)
    var provider: String?

    @Option(name: .long("color"), help: "Accent color as #RRGGBB")
    var color: String?

    @Flag(name: .long("reset"), help: "Restore the provider's default color")
    var reset: Bool = false
}

private struct ConfigSetAccentResult: Encodable {
    let provider: String
    let color: String
    let overridden: Bool
}

struct ConfigProviderToggleOptions: CommanderParsable {
    @OptionGroup
    var common: CLICommonOptions

    @Option(name: .long("provider"), help: ProviderHelp.optionHelp)
    var provider: String?
}

private struct ConfigSetAPIKeyResult: Encodable {
    let provider: String
    let enabled: Bool
    let configPath: String
}

struct ConfigProviderStatusResult: Encodable, Equatable {
    let provider: String
    let displayName: String
    let enabled: Bool
    let defaultEnabled: Bool
}

struct ConfigProviderCatalogEntry: Encodable, Equatable {
    let provider: String
    let cliName: String
    let displayName: String
    let shortDisplayName: String
    let enabled: Bool
    let defaultEnabled: Bool
    /// Resolved accent: the config override when set, otherwise the shipped brand color.
    let color: String
    let defaultColor: String
    let accentColorOverridden: Bool
    let progressUsesBrandColor: Bool
    let iconResourceName: String
    let sessionLabel: String
    let weeklyLabel: String
    let opusLabel: String?
    let supportsOpus: Bool
    let supportsCredits: Bool
    let supportsTokenCost: Bool
    let supportsAPIKey: Bool
    let apiKeyConfigured: Bool
    let webSourceBlocked: Bool
    let manualCookieSupported: Bool
    let manualCookieConfigured: Bool
    let usesAccountFallback: Bool
    let dashboardURL: String?
    let subscriptionDashboardURL: String?
    let statusPageURL: String?
    let statusLinkURL: String?
    let changelogURL: String?
}

private struct ConfigProviderToggleResult: Encodable {
    let provider: String
    let displayName: String
    let enabled: Bool
    let configPath: String
}
