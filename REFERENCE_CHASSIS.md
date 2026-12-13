# Chassis Blueprint: Modular Windows 11 WinUI 3 Platform

> Concise master blueprint for Windows 11 desktop apps using **WinUI 3 (Windows App SDK)**, **.NET 10 (LTS)**, and **Microsoft Fluent 2** (`https://fluent2.microsoft.design`).

## 1. Non-Negotiable Project & Platform Standards
1. **Follow `GEMINI.md` & Blueprint:** Always read and follow `GEMINI.md` and `REFERENCE_CHASSIS.md` as the single source of truth.
2. **Git, Conventional Commits & SemVer:** Always initialize Git (`git init` + `.gitignore` excluding `bin/`, `obj/`, `releases/`, `temp_publish/`, `*.user`, `.vs/`, `*.pat`) and **always stage and commit all changes** after every logical change or phase using Conventional Commits (`<type>(<scope>): <summary>` + bulleted body; push only on request). Version all apps with **SemVer** (`Major.Minor.Patch[-PreRelease]`).
3. **GNU GPL v3.0 License, Changelog & README Policy:** Every repo ships a **GNU GPL v3.0** `LICENSE`, maintains `CHANGELOG.md` + in-app timeline changelog (**written in clear end-user language, no developer jargon**), and includes in `README.md`:
   - `Code Signing Policy`: `Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/)`
   - `Privacy Policy`: `This program will not transfer any information to other networked systems`
4. **Zero-Hardcoding:** Resolve app name, title, mutex key (`Chassis_SingleInstance_<EntryAssemblyName>`), `%AppData%\<AppName>\`, and version badges dynamically from `Assembly.GetEntryAssembly()` via `AppVersion`.
5. **XAML-Free Core & Modularity:** Keep `Chassis.Core` (`net10.0`) 100% XAML-free. Keep `Chassis.Core` and `Chassis.UI` domain-agnostic; mount app features exclusively via `IChassisModule` from the user's app spec.
6. **GitHub Releases (Single `.exe` + `.zip`):** Distribute deterministic, compressed self-contained single-file `win-x64` releases via `.\scripts\build-release.ps1` and `.github/workflows/release.yml` (SignPath.io + provenance). Keep `releases/v<Version>/` and `releases/latest/` clean with **strictly 2 files**: `<AppName>-v<Version>.exe` + `<AppName>-v<Version>.zip` (no `app/` subfolder or extra loose files locally; pass `-IncludeMetadata` in CI for `releases.json`/`checksum.sha256`).

---

## 2. 3-Layer Architecture & Build Config

### 2.1 Solution Layers
| Layer | Project | TFM | Contents |
| :--- | :--- | :--- | :--- |
| **Core** | `Chassis.Core` | `net10.0` | `Versioning/` (`AppVersion`, `SemVersion`), `Paths/`, `Settings/`, `Diagnostics/`, `Localization/`, `KnowledgeBase/`, `Changelog/`, `Updates/`, `Modules/` (`IChassisModule`), plus opt-in `Data/` (`IDataStore<T>`). |
| **UI** | `Chassis.UI` | `net10.0-windows10.0.26100.0` | `Controls/` (`ChassisTitleBar`, `SettingsCard`), `Dialogs/` (`ChassisWhatsNewDialog`), `Navigation/` (`INavigationRegistry`, `ISettingsCategoryProvider`), `Theme/` (`ThemeManager`), `Themes/Generic.xaml`. |
| **Host** | `<AppName>` | `net10.0-windows10.0.26100.0` | `Program.cs`, `app.manifest` (`PerMonitorV2`, `asInvoker`), `App.xaml(.cs)`, `MainWindow.xaml(.cs)`, `Assets/Locales/*.json`, `Views/{Home,Help,Settings}View`, and optional `Modules/<Feature>/`. |

### 2.2 MSBuild (`Directory.Build.props` & `.csproj`)
```xml
<Project>
  <PropertyGroup>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <LangVersion>latest</LangVersion>
    <Version Condition="'$(Version)' == ''">0.1.0</Version>
    <InformationalVersion Condition="'$(InformationalVersion)' == ''">$(Version)</InformationalVersion>
    <WindowsAppSDKVersion Condition="'$(WindowsAppSDKVersion)' == ''">1.6.250205002</WindowsAppSDKVersion>
    <WindowsSDKBuildToolsVersion Condition="'$(WindowsSDKBuildToolsVersion)' == ''">10.0.26100.1742</WindowsSDKBuildToolsVersion>
    <MicrosoftExtensionsVersion Condition="'$(MicrosoftExtensionsVersion)' == ''">10.0.0</MicrosoftExtensionsVersion>
    <AppxMSBuildToolsPath>$(MSBuildThisFileDirectory)tools\AppxShim\bin\Release\net10.0\</AppxMSBuildToolsPath>
  </PropertyGroup>
  <PropertyGroup Condition="Exists('$(AppxMSBuildToolsPath)Microsoft.Build.AppxPackage.dll')">
    <PriProjTaskAssembly>$(AppxMSBuildToolsPath)Microsoft.Build.Packaging.Pri.Tasks.dll</PriProjTaskAssembly>
    <AppxMSBuildTaskAssembly>$(AppxMSBuildToolsPath)Microsoft.Build.AppxPackage.dll</AppxMSBuildTaskAssembly>
  </PropertyGroup>
</Project>
```
- **`Chassis.Core.csproj`**: `net10.0` + `Microsoft.Extensions.DependencyInjection.Abstractions` `$(MicrosoftExtensionsVersion)`. Zero WinUI refs.
- **`Chassis.UI.csproj`**: `net10.0-windows10.0.26100.0`, `Platforms=x64`, `RuntimeIdentifiers=win-x64`, `UseWinUI=true`, `WinUISDKReferences=false`, `EnableMsixTooling=true`, `Microsoft.WindowsAppSDK` + `Microsoft.Windows.SDK.BuildTools` + `ProjectReference` to `Chassis.Core`.
- **`<AppName>.csproj` (`WinExe`)**: adds `TargetPlatformMinVersion=10.0.17763.0`, `ApplicationManifest=app.manifest`, `DefineConstants=DISABLE_XAML_GENERATED_MAIN`, `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`, `SelfContained=true`, `PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`, `EnableCompressionInSingleFile=true`, `PublishReadyToRun=false`, `ErrorOnDuplicatePublishOutputFiles=false`, `NoWarn=NETSDK1244`, `Deterministic=true`, `ContinuousIntegrationBuild` (in CI), `SatelliteResourceLanguages=nl-NL;en-US`, Release `DebugType=none`/`DebugSymbols=false`/`CopyOutputSymbolsToPublishDirectory=false`, `Microsoft.Extensions.DependencyInjection`, `EmbeddedResource` (`Assets\Locales\*.json`), `Content` (`Assets\**\*`).
- **Rule:** Never set `WindowsAppSDKSelfContained` or `DISABLE_XAML_GENERATED_MAIN` in library `.csproj` files. If `tools/AppxShim/` exists, build it first (`dotnet build tools/AppxShim -c Release`).

---

## 3. Core Service Contracts (`Chassis.Core` & `Chassis.UI`)
```csharp
public interface IChassisModule { string ModuleId { get; } void RegisterServices(IServiceCollection s); void Initialize(IServiceProvider p); }
public interface IPathService { string RootDirectory, ConfigDirectory, DataDirectory, ExportsDirectory, LogsDirectory, SettingsFilePath { get; } void EnsureDirectoriesExist(); }
public interface ISettingsService { AppSettings Current { get; } event Action<AppSettings>? SettingsChanged; void Save(); void Update(Action<AppSettings> mutate, bool autoSave = true); T GetOption<T>(string key, T defaultValue); void SetOption<T>(string key, T value, bool autoSave = true); }
public interface IDataStore<T> { Task<IReadOnlyList<T>> LoadAllAsync(string col, CancellationToken ct = default); Task SaveAllAsync(string col, IEnumerable<T> items, CancellationToken ct = default); Task UpsertAsync(string col, T item, Func<T, string> key, CancellationToken ct = default); Task DeleteAsync(string col, string keyVal, Func<T, string> key, CancellationToken ct = default); }
public sealed record NavigationItemDescriptor(string Id, string TitleLocalizationKey, string Glyph, Func<UIElement> ViewFactory, VirtualKey AcceleratorKey = VirtualKey.None, int Order = 0, bool ShowInNav = true);
public sealed record SettingsCategoryDescriptor(string Id, string TitleLocalizationKey, Func<UIElement> SectionFactory, int Order = 100);
```
- **`ThemeManager`:** `StandardAccentPresets` (`#0078D4`, `#107C10`, `#D83B01`, `#8764B8`, `#FF8C00`, `#00B7C3`), `IsDarkTheme`, `ThemeChanged`, `AttachWindow(window, root)`, `RefreshFromSettings()`, `GetAdaptiveAccent{Color,Brush,TintBrush}()`, `GetText{Primary,Secondary,Disabled}Brush()`, `GetCard{Background,Border}Brush()`, `Get{Success,Caution,Critical}Brush()`, `BindInteractiveButton(btn, Func<bool> isSelected)`, `RefreshInteractiveButton(btn)`. **Never read `Application.Current.Resources[...]` in C# or overwrite `btn.Tag`.**
- **`IUpdateService`:** Read-only GitHub Releases / local `releases.json` checker (`UpdateCheckFrequency`: `Startup`/`Daily`/`Weekly`/`Manual` default, `IncludePreReleases`, `LastUpdateCheckUtc`), `ShouldShowWhatsNew(settings)` (quiet on clean first start), `CheckForUpdatesAsync`, `CheckForGitHubUpdatesAsync`, `VerifyPayloadHash(path, sha256)`, and `TryOpenReleasePage(manifest)` (no binary downloads to `%AppData%`).
- **`LocalizationService`:** Auto-discovers `Assets/Locales/*.json` + embedded `.json` + `%AppData%\<App>\config\locales\<culture>.json`.

---

## 4. Fluent 2 Visual Tokens, Layout & Breakpoints

### 4.1 3 Material Layers & `App.xaml` `ThemeDictionaries`
- **Layer 0 (Canvas):** `MicaBackdrop { Kind = MicaKind.BaseAlt }` + `DwmSetWindowAttribute(hwnd, 38, DWMSBT_TABBEDWINDOW=4)` + `20` dark mode; root Grid `Background="Transparent"`.
- **Layer 1 (Surface):** Cards/rows use `CardBackgroundFillColorDefaultBrush` + `1px` `CardStrokeColorDefaultBrush`, `CornerRadius="8"`, **no `DropShadow`**.
- **Layer 2 (Overlay):** `Flyout`, `ContentDialog` use Acrylic + `1px` border.

Merge `<XamlControlsResources xmlns="using:Microsoft.UI.Xaml.Controls" />` and define identical **`Default`** and **`Dark`** dictionaries plus **`Light`**:

| Resource Key (`SolidColorBrush`) | `Default` / `Dark` | `Light` | Fluent 2 Role / State |
| :--- | :--- | :--- | :--- |
| `CardBackgroundFillColorDefaultBrush` | `#18FFFFFF` | `#C8FFFFFF` | Layer 1 Card fill |
| `CardStrokeColorDefaultBrush` | `#28FFFFFF` | `#14000000` | Layer 1 `1px` border |
| `ButtonBackground` / `PointerOver` | `#1FFFFFFF` / `#2EFFFFFF` | `#F4FFFFFF` / `#EAEAEA` | State 1 Rest / State 2 Gray Hover |
| `ButtonBackgroundPressed` / `Disabled` | `#12FFFFFF` / `#0DFFFFFF` | `#DADADA` / `#70F4F4F4` | State 3 Pressed / State 4 Disabled |
| `ButtonBorderBrush` | `#2EFFFFFF` | `#1A000000` | Rest/Hover `1px` border |
| `ButtonForeground` / `PointerOver` | `#FFFFFFFF` | `#E4000000` | Text/Icon Rest & Hover |
| `ButtonForegroundPressed` / `Disabled` | `#C8FFFFFF` / `#5DFFFFFF` | `#96000000` / `#5C000000` | Text/Icon Pressed / Disabled |
| `TextFillColorPrimaryBrush` / `Secondary` / `Disabled` | `#FFFFFFFF` / `#C8FFFFFF` / `#5DFFFFFF` | `#E4000000` / `#96000000` / `#5C000000` | Typography ramp |
| `SystemFillColorSuccessBrush` / `Caution` / `Critical` | `#6CCB5F` / `#FCE100` / `#FF99A4` | `#0F7B0F` / `#9D5D00` / `#C42B1C` | Semantic badges & dots |

- **State 5 (Selected):** Keep Rest fill, switch `BorderBrush` & `Foreground` to adaptive accent; add `3px` vertical accent bar on list rows. Keep `FontWeight="SemiBold"` and `BorderThickness="1"` fixed across all 5 states (Zero Layout Shift).
- **HSL Accent Contrast (WCAG AA 4.5:1+):** Dark mode `L in [0.62, 0.80]`, `S <= 0.95`; Light mode `L in [0.26, 0.38]`, `S >= 0.55`. Two custom slots (`PersonalAccentPreset1Hex`, `PersonalAccentPreset2Hex`, render only non-empty) + `(+)` `ColorPicker` (`IsAlphaEnabled="False"`).

### 4.2 Type, Icons, Geometry & Breakpoints
- **Fonts:** `Segoe UI Variable {Small, Text, Display}` (`Caption 12/400`, `Body 14/400`, `BodyStrong 14-15/600`, `Subtitle 20/600`, `Title 24-28/600`); `Cascadia Mono, Consolas` (`12/400`) for code/paths.
- **Icons:** Exclusively `FontIcon` (`Segoe Fluent Icons`, `16px` cards/nav, `14px` titlebar; crisp glyphs `\uE80F`, `\uE713`, `\uE897`, `\uED15`, `\uE73E`). Set `AutomationProperties.Name` + `ToolTipService.SetToolTip` on all icon-only buttons.
- **Grid & Radii:** `4px` spacing (`24px` page padding, `8-12px` gaps); `8px` cards/dialogs, `4-6px` buttons/inputs, `50%` pills/swatches; `150-250ms` transitions gated by `AnimationsEnabled`.

| Area | Layout & Breakpoints |
| :--- | :--- |
| `MainWindow` | Min `420 x 480 px` (or `1280 x 720 px` for master-detail) scaled by `GetDpiForWindow(hwnd)/96.0` via `WM_GETMINMAXINFO`; persist `Window{Width,Height,X,Y}` & `IsWindowMaximized` in `AppSettings` clamped to `DisplayArea.WorkArea` |
| `ChassisTitleBar` (`40px`) | `[Logo 22px + Title + VersionBadge(24px->Changelog)] [Drag(*)] [Feedback(\uED15, WIP disabled) \| Help(\uE897 + unread dot)] [140px margin]`; shortens badge `< 480px` |
| Top Nav (`52px`) | Left tabs (`Order < 900`), right `Settings` (`Order >= 900`), `h=36, p=12,6, r=6`; hides labels `< 660px`; `ShowInNav: false` for Titlebar-only items (`Help`) |
| `SettingsCard` | `r=8, p=20,16`; stacks `ActionContent` to row 1 `< 600px` |
| Page Views (`*`) | Shell views centered at `MaxWidth="1000"`; `HomeView` stacks `< 640px`; `HelpView` index `300 -> 220px < 760px`; `Settings` pills -> `ComboBox < 720px` |

---

## 5. Quickstart Screens & Lifecycle
- **`HomeView`:** Centered `MaxWidth="1000"` canvas (`AppVersion.ProductTitle`, `ShortDisplayVersion`). Present the app's primary dashboard; keep bare quickstarts focused on platform readiness and navigation to Help/Settings without invented business features.
- **`HelpView`:** Header + `Documentation`/`Changelog` pills (with a `7px` accent `ChangelogUnreadDot` next to `ChangelogModeLabel`, synced live with `ChassisTitleBar` via `_changelog.UnreadStateChanged`; subscribe/unsubscribe in `Loaded`/`Unloaded`) + search & category `ComboBox` + split viewport with **two independent `ScrollViewer`s** (left index with `3px` accent bar; right detail). Changelog draws `2px` timeline with `IsLatest` marker, localized `[Added/Changed/Fixed]`, calls `MarkCurrentAsViewed()` on open, and uses **end-user language only (no developer jargon)**.
- **`SettingsView`:** Categories (`All`, `Appearance`, `Language`, `Storage & Updates` + `ISettingsCategoryProvider`); Theme, System Accent, Swatches+`ColorPicker`, Language switcher (hide if `< 2`), `%AppData%`/Logs open, read-only GitHub Update check.
- **Feedback Button (WIP):** Keep the Feedback button (`\uED15`) visible in `ChassisTitleBar` as **disabled / greyed out (`IsEnabled = false`)** with a `"Feedback (WIP)"` tooltip until a feedback backend is explicitly requested.
- **`ChassisWhatsNewDialog`:** Layer 2 `ContentDialog` (`r=8`) showing the latest `ChangelogRelease` in a scrollable (`MaxHeight="300"`) Layer 1 card once when `ShouldShowWhatsNew` is true; always calls `MarkCurrentAsViewed()` and clears `PendingWhatsNewVersion = null` in `finally`.
- **Single-Instance `Program.cs`:** Instantiate views lazily via `ViewFactory`. In `Program.cs`, initialize `MICROSOFT_WINDOWSAPPRUNTIME_BASE_DIRECTORY` in a `[ModuleInitializer]` before `AppInstance.FindOrRegisterForKey($"Chassis_SingleInstance_{AppVersion.EntryAssemblyName}")`, and start WinUI via `Application.Start(p => { SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread())); new App(); });`.

---

## 6. Storage, Mandatory WinUI 3 Guards & Security
- **`%AppData%\<EntryAssemblyName>\`:** `config\settings.json`, `data\*.json`, `exports\`, `logs\crash_*.log` (keep newest 20 by `CreationTimeUtc`). Atomic writes via `.tmp` + `File.Move(tmp, target, overwrite: true)`. Encrypt user tokens via Windows DPAPI (`DataProtectionScope.CurrentUser`), never plaintext `settings.json`.
- **WinUI 3 Guards:** `SettingsCard` inherits `UserControl` (not `sealed Border`); never call `ComboBox.Items.Clear()` during live language switches (`COMException`); name static window `MainWindow.Instance` (`CS0108`) and set both `Title` and `_appWindow.Title`; never mutate/reparent visual-tree containers inside live `PointerMoved` drag handlers; set `RootGrid.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;` before adding `F1` / `Ctrl+1..9` accelerators.
- **JSON & Storage Hardening:** Enforce size caps (`1 MB` single import, `5 MB` `JsonDataStore<T>`) and `MaxDepth = 16`; implement `ISanitizable.Sanitize()` on importable models; use `PathService.SanitizeFileName(...)` for save pickers; quarantine corrupt/oversized `JsonDataStore<T>` files (after closing stream) to `<file>.corrupt_<yyyyMMddHHmmss>.bak`.
- **Concurrency & Disposal:** Wrap `async void` timer callbacks in `try/catch`; use idempotent `Dispose()` via `Interlocked.Exchange` (stop timers, cancel CTS, catch `OperationCanceledException` / `ObjectDisposedException` around `SemaphoreSlim`).
- **Release Quality & AV Hygiene:** Allow only `https://` for remote update manifests (local file paths allowed for tests). Keep `app.manifest` at `asInvoker` with `<assemblyIdentity version="..." />` synced to app version; never combine `ProcessWindowStyle.Hidden` with `Verb = "runas"`. For optional hardware/USB HID modules, re-verify `HidD_GetAttributes`/`HidP_GetCaps` on opened handles, use `CancelIoEx` + `GetOverlappedResult`, and prefer `GetKeyState` over `GetAsyncKeyState`.

---

## 7. 5-Phase Execution & Release Protocol
0. **Phase 0 — Scope Gate & Git Init:** Initialize Git (`git init` + `.gitignore` + `LICENSE` GPL v3.0 + `CHANGELOG.md` + baseline commit), inspect prompt, keep bare quickstarts domain-neutral.
1. **Phase 1 — Foundation:** Build `tools/AppxShim` (if present), scaffold `Directory.Build.props`, `.slnx`, `src/Chassis.Core` (0% XAML), verify `dotnet build src/Chassis.Core -c Release`.
2. **Phase 2 — Quickstart Shell:** Build `Chassis.UI` and Host shell (`Program.cs`, `App.xaml(.cs)`, `MainWindow`, `HomeView`, `HelpView`, `SettingsView`, `Assets/Locales/*.json`, disabled WIP Feedback button).
3. **Phase 3 — Domain (`IChassisModule`):** Implement only user-specified modules and localizations.
4. **Phase 4 — Verify, Release & Commit:** Add xUnit tests in `tests/Chassis.Tests`, verify `dotnet build` (`0 Warnings, 0 Errors`) + `dotnet test -c Release`, run `.\scripts\build-release.ps1` (outputs strictly `<AppName>-v<Version>.exe` + `<AppName>-v<Version>.zip` into `releases/v<Version>/` and `releases/latest/`; CI adds `-IncludeMetadata`, SignPath.io, and `attest-build-provenance@v2`), smoke-test launch, update `CHANGELOG.md` (end-user language), and **always stage and commit all changes** using Conventional Commits.
