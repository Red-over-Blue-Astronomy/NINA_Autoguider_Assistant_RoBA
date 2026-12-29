using Microsoft.Win32;
using NINA.Core.Utility;
using NINA.Plugin;
using NINA.Plugin.Interfaces;
using NINA.Profile;
using NINA.Profile.Interfaces;
using System;
using System.ComponentModel;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace AutoguiderAssistant {

    /// <summary>
    /// Three switches, each saved in the active NINA profile and each off until the user turns it on:
    ///
    /// 1. Open MetaGuide when NINA starts. NINA can not open MetaGuide by itself, so the plugin starts it.
    ///    If MetaGuide is already running, nothing is started (and that copy is never closed by this plugin).
    /// 2. Close MetaGuide when NINA closes.
    /// 3. Close PHD2 when NINA closes. NINA already opens PHD2 by itself, so there is no switch to open it.
    ///
    /// The two close switches only ever close a copy that NINA itself opened:
    ///  - MetaGuide: the copy this plugin started, or any MetaGuide that this NINA started (its parent process is
    ///    this NINA and it was started after this NINA started).
    ///  - PHD2: only the one that is listening on the PHD2 server port of the NINA profile, whose parent process is
    ///    this NINA and that was started after this NINA started. If the PHD2 server address in the profile is not
    ///    this computer, nothing is done.
    /// A copy opened by hand, or open before NINA, is left alone. If it can not be proven that NINA opened it, it
    /// is left open.
    ///
    /// Closing asks the program's window to close, like clicking the X (CloseMainWindow). Never a kill.
    /// NINA calls Initialize() when it starts and Teardown() when it closes; that is where this all happens.
    /// </summary>
    [Export(typeof(IPluginManifest))]
    public class AutoguiderAssistantPlugin : PluginBase, INotifyPropertyChanged {

        private const string MetaGuideProcessName = "MetaGuide";
        private const string MetaGuideFileName = "MetaGuide.exe";

        private readonly IProfileService profileService;
        private readonly int ownProcessId = Environment.ProcessId;

        // The MetaGuide this plugin started in this NINA session (id and start time, so a reused id is never mistaken for it)
        private readonly object launchLock = new object();
        private int launchedMetaGuideId;
        private DateTime? launchedMetaGuideStart;

        [ImportingConstructor]
        public AutoguiderAssistantPlugin(IProfileService profileService) {
            this.profileService = profileService;
            PluginSettings = new PluginOptionsAccessor(profileService, Guid.Parse(Identifier));
        }

        // ---- Settings (shown on this plugin's page under Options > Plugins) ---------------------------------
        // Saved in the active NINA profile, so every profile has its own switches.

        public IPluginOptionsAccessor PluginSettings { get; }

        public bool OpenMetaGuideAtLaunch {
            get => PluginSettings.GetValueBoolean(nameof(OpenMetaGuideAtLaunch), false);
            set {
                PluginSettings.SetValueBoolean(nameof(OpenMetaGuideAtLaunch), value);
                RaisePropertyChanged();
            }
        }

        public bool CloseMetaGuideAtClose {
            get => PluginSettings.GetValueBoolean(nameof(CloseMetaGuideAtClose), false);
            set {
                PluginSettings.SetValueBoolean(nameof(CloseMetaGuideAtClose), value);
                RaisePropertyChanged();
            }
        }

        public bool ClosePhd2AtClose {
            get => PluginSettings.GetValueBoolean(nameof(ClosePhd2AtClose), false);
            set {
                PluginSettings.SetValueBoolean(nameof(ClosePhd2AtClose), value);
                RaisePropertyChanged();
            }
        }

        // Where MetaGuide.exe is. EMPTY by default: then the plugin looks for it by itself.
        public string MetaGuideLocation {
            get => PluginSettings.GetValueString(nameof(MetaGuideLocation), "");
            set {
                PluginSettings.SetValueString(nameof(MetaGuideLocation), (value ?? "").Trim().Trim('"'));
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(MetaGuideStatus));
            }
        }

        // One line under the location box: what the plugin would start
        public string MetaGuideStatus {
            get {
                string found = FindMetaGuide();
                if (found != null) {
                    return "MetaGuide found: " + found;
                }
                return string.IsNullOrWhiteSpace(MetaGuideLocation)
                    ? "MetaGuide was not found. Enter the location of MetaGuide.exe above."
                    : "MetaGuide.exe was not found at the location entered above.";
            }
        }

        // Clicking the location box on the options page: a file window opens at the most likely folder,
        // and the user clicks through to MetaGuide.exe like in any other open window.
        public void BrowseForMetaGuide() {
            try {
                var dialog = new OpenFileDialog {
                    Title = "Find MetaGuide.exe",
                    Filter = "MetaGuide|MetaGuide.exe|Programs (*.exe)|*.exe|All files (*.*)|*.*",
                    CheckFileExists = true,
                    FileName = ""
                };
                string folder = MostLikelyMetaGuideFolder();
                if (!string.IsNullOrEmpty(folder)) {
                    dialog.InitialDirectory = folder;
                }
                if (dialog.ShowDialog() == true) {
                    MetaGuideLocation = dialog.FileName;
                }
            } catch (Exception ex) {
                Logger.Warning("Autoguider Assistant: could not open the file window: " + ex.Message);
            }
        }

        // Where the file window starts: the folder of the MetaGuide already found or entered, else
        // MetaGuide's usual folder, else Program Files
        private string MostLikelyMetaGuideFolder() {
            string found = FindMetaGuide();
            if (found != null) {
                return Path.GetDirectoryName(found);
            }

            string entered = (MetaGuideLocation ?? "").Trim().Trim('"');
            if (entered.Length > 0) {
                string dir = Directory.Exists(entered) ? entered : Path.GetDirectoryName(entered);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) {
                    return dir;
                }
            }

            var folderTypes = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles };
            foreach (var folderType in folderTypes) {
                string programFiles = Environment.GetFolderPath(folderType);
                if (string.IsNullOrEmpty(programFiles)) {
                    continue;
                }
                string usual = Path.Combine(programFiles, "MetaGuide");
                if (Directory.Exists(usual)) {
                    return usual;
                }
            }
            foreach (var folderType in folderTypes) {
                string programFiles = Environment.GetFolderPath(folderType);
                if (!string.IsNullOrEmpty(programFiles) && Directory.Exists(programFiles)) {
                    return programFiles;
                }
            }
            return null;
        }

        // A different NINA profile has been loaded: the page shows that profile's switches
        private void OnProfileChanged(object sender, EventArgs e) {
            RaisePropertyChanged(nameof(OpenMetaGuideAtLaunch));
            RaisePropertyChanged(nameof(CloseMetaGuideAtClose));
            RaisePropertyChanged(nameof(ClosePhd2AtClose));
            RaisePropertyChanged(nameof(MetaGuideLocation));
            RaisePropertyChanged(nameof(MetaGuideStatus));
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void RaisePropertyChanged([CallerMemberName] string propertyName = null) =>
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        // ---- NINA starts and closes -------------------------------------------------------------------------

        public override Task Initialize() {
            profileService.ProfileChanged += OnProfileChanged;
            Logger.Info("Autoguider Assistant: loaded.");

            // Started on its own thread so NINA's start-up is never held up
            if (OpenMetaGuideAtLaunch) {
                Task.Run(() => OpenMetaGuide());
            } else {
                Logger.Info("Autoguider Assistant: 'Open MetaGuide when NINA starts' is off.");
            }
            return Task.CompletedTask;
        }

        public override Task Teardown() {
            profileService.ProfileChanged -= OnProfileChanged;

            // NINA is closing
            try {
                if (CloseMetaGuideAtClose) {
                    CloseMetaGuideIfNinaOpenedIt();
                } else {
                    Logger.Info("Autoguider Assistant: 'Close MetaGuide when NINA closes' is off.");
                }
            } catch (Exception ex) {
                Logger.Error(ex);
            }

            try {
                if (ClosePhd2AtClose) {
                    ClosePhd2IfNinaStartedIt();
                } else {
                    Logger.Info("Autoguider Assistant: 'Close PHD2 when NINA closes' is off.");
                }
            } catch (Exception ex) {
                Logger.Error(ex);
            }

            return Task.CompletedTask;
        }

        // ---- MetaGuide: open --------------------------------------------------------------------------------

        private void OpenMetaGuide() {
            try {
                // A MetaGuide that is already open is left alone: no second copy, and it is not closed later
                var running = Process.GetProcessesByName(MetaGuideProcessName);
                bool alreadyOpen = running.Length > 0;
                foreach (var existing in running) {
                    existing.Dispose();
                }
                if (alreadyOpen) {
                    Logger.Info("Autoguider Assistant: MetaGuide is already running, so nothing is opened. This copy was not opened by NINA and will not be closed.");
                    return;
                }

                string exe = FindMetaGuide();
                if (exe == null) {
                    Logger.Warning("Autoguider Assistant: MetaGuide.exe was not found, so MetaGuide was not opened. Enter its location in the plugin options.");
                    NINA.Core.Utility.Notification.Notification.ShowWarning(
                        "Autoguider Assistant: MetaGuide.exe was not found. Enter its location in the plugin options.");
                    return;
                }

                var info = new ProcessStartInfo {
                    FileName = exe,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    UseShellExecute = true
                };

                using (var process = Process.Start(info)) {
                    if (process == null) {
                        Logger.Warning("Autoguider Assistant: Windows did not report a process for MetaGuide. It may have opened, but it will not be closed by this plugin.");
                        return;
                    }

                    DateTime? started = null;
                    try {
                        started = process.StartTime;
                    } catch (Exception) {
                        // Not readable (for example if MetaGuide runs as administrator): the parent check is used instead later
                    }

                    lock (launchLock) {
                        launchedMetaGuideId = process.Id;
                        launchedMetaGuideStart = started;
                    }
                    Logger.Info("Autoguider Assistant: opened MetaGuide (process " + process.Id + ") from " + exe + ".");
                }
            } catch (Exception ex) {
                Logger.Error(ex);
                NINA.Core.Utility.Notification.Notification.ShowError(
                    "Autoguider Assistant: could not open MetaGuide (" + ex.Message + ").");
            }
        }

        // The location entered on the options page, or else where MetaGuide is normally installed, or else where
        // Windows says it was installed. Null if MetaGuide.exe can not be found.
        private string FindMetaGuide() {
            try {
                string entered = MetaGuideLocation;
                if (!string.IsNullOrWhiteSpace(entered)) {
                    string path = entered.Trim().Trim('"');
                    if (Directory.Exists(path)) {
                        path = Path.Combine(path, MetaGuideFileName);
                    }
                    return File.Exists(path) ? path : null;
                }

                foreach (var folderType in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }) {
                    string programFiles = Environment.GetFolderPath(folderType);
                    if (string.IsNullOrEmpty(programFiles)) {
                        continue;
                    }
                    string candidate = Path.Combine(programFiles, "MetaGuide", MetaGuideFileName);
                    if (File.Exists(candidate)) {
                        return candidate;
                    }
                }

                return FindMetaGuideInRegistry();
            } catch (Exception ex) {
                Logger.Warning("Autoguider Assistant: could not look for MetaGuide: " + ex.Message);
                return null;
            }
        }

        // Windows' list of installed programs: the MetaGuide entry says where it was installed
        private static string FindMetaGuideInRegistry() {
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser }) {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 }) {
                    try {
                        using (var baseKey = RegistryKey.OpenBaseKey(hive, view))
                        using (var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) {
                            if (uninstall == null) {
                                continue;
                            }
                            foreach (var name in uninstall.GetSubKeyNames()) {
                                using (var app = uninstall.OpenSubKey(name)) {
                                    var display = app?.GetValue("DisplayName") as string;
                                    if (display == null || display.IndexOf("MetaGuide", StringComparison.OrdinalIgnoreCase) < 0) {
                                        continue;
                                    }
                                    string found = ExeFromRegistryEntry(app);
                                    if (found != null) {
                                        return found;
                                    }
                                }
                            }
                        }
                    } catch (Exception) {
                        // This part of the registry can not be read: try the next one
                    }
                }
            }
            return null;
        }

        private static string ExeFromRegistryEntry(RegistryKey app) {
            string location = app.GetValue("InstallLocation") as string;
            if (!string.IsNullOrWhiteSpace(location)) {
                string candidate = Path.Combine(location.Trim().Trim('"'), MetaGuideFileName);
                if (File.Exists(candidate)) {
                    return candidate;
                }
            }

            // The uninstaller and the icon sit in the same folder as MetaGuide.exe
            foreach (var valueName in new[] { "DisplayIcon", "UninstallString" }) {
                string text = app.GetValue(valueName) as string;
                if (string.IsNullOrWhiteSpace(text)) {
                    continue;
                }
                text = text.Trim();
                int end = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (end < 0) {
                    continue;
                }
                string exePath = text.Substring(0, end + 4).Trim('"');
                string folder = Path.GetDirectoryName(exePath);
                if (string.IsNullOrEmpty(folder)) {
                    continue;
                }
                string candidate = Path.Combine(folder, MetaGuideFileName);
                if (File.Exists(candidate)) {
                    return candidate;
                }
            }
            return null;
        }

        // ---- MetaGuide: close -------------------------------------------------------------------------------
        // Only a MetaGuide that this NINA opened:
        //   - the copy this plugin started (same process id and the same start time), or
        //   - any other MetaGuide whose parent process is THIS NINA and that was started after this NINA started.
        // A MetaGuide that was open before NINA, or that was opened by hand, is left alone.

        private void CloseMetaGuideIfNinaOpenedIt() {
            var running = Process.GetProcessesByName(MetaGuideProcessName);
            if (running.Length == 0) {
                Logger.Info("Autoguider Assistant: MetaGuide is not running.");
                return;
            }

            DateTime ninaStart;
            using (var self = Process.GetCurrentProcess()) {
                ninaStart = self.StartTime;
            }

            int launchedId;
            DateTime? launchedStart;
            lock (launchLock) {
                launchedId = launchedMetaGuideId;
                launchedStart = launchedMetaGuideStart;
            }

            foreach (var candidate in running) {
                bool close = false;
                try {
                    close = OpenedByThisNina(candidate, ninaStart, launchedId, launchedStart);
                    if (!close) {
                        Logger.Info("Autoguider Assistant: MetaGuide (process " + candidate.Id + ") was not opened by this NINA, leaving it open.");
                    }
                } catch (Exception ex) {
                    // If it can not be proven that NINA opened it, it is left open.
                    Logger.Warning("Autoguider Assistant: could not check MetaGuide (process " + candidate.Id + "), leaving it open: " + ex.Message);
                }

                if (close) {
                    Logger.Info("Autoguider Assistant: closing MetaGuide (process " + candidate.Id + "), because NINA opened it.");
                    ProcessTools.AskToClose(candidate, "MetaGuide");   // also disposes the process object
                } else {
                    candidate.Dispose();
                }
            }
        }

        private bool OpenedByThisNina(Process candidate, DateTime ninaStart, int launchedId, DateTime? launchedStart) {
            if (launchedId != 0 && candidate.Id == launchedId && launchedStart.HasValue && candidate.StartTime == launchedStart.Value) {
                // The copy this plugin started. A different start time means the id was reused by another program.
                return true;
            }
            // Not proven by the start time (for example the start time could not be read when MetaGuide was opened,
            // or the id was reused): it is only closed if NINA is its parent and it started after NINA did.
            int parentId = ProcessTools.GetParentProcessId(candidate.Id);
            return parentId == ownProcessId && candidate.StartTime >= ninaStart;
        }

        // ---- PHD2: close ------------------------------------------------------------------------------------
        // Only ONE PHD2 is ever closed, and only when all of this is true:
        //   - it is the process that is listening on the PHD2 server port of the NINA profile,
        //   - its parent process is THIS NINA (NINA starts PHD2 itself, so PHD2 is a child process of NINA),
        //   - it was started after this NINA started (so a PHD2 left over from an earlier NINA can never match).
        // A PHD2 that was open before NINA, one opened by hand and any other PHD2 instance is left alone.

        private void ClosePhd2IfNinaStartedIt() {
            Process target = null;
            try {
                if (!TryGetPhd2Server(out IPAddress address, out int port)) {
                    return;
                }

                var running = Process.GetProcessesByName("phd2");
                if (running.Length == 0) {
                    Logger.Info("Autoguider Assistant: PHD2 is not running.");
                    return;
                }

                int ownerId = ProcessTools.GetListeningProcessId(address, port);
                if (ownerId == 0) {
                    Logger.Info("Autoguider Assistant: nothing is listening on " + address + ":" + port + ", so no PHD2 is closed.");
                    foreach (var other in running) {
                        other.Dispose();
                    }
                    return;
                }

                DateTime ninaStart;
                using (var self = Process.GetCurrentProcess()) {
                    ninaStart = self.StartTime;
                }

                foreach (var candidate in running) {
                    if (candidate.Id != ownerId) {
                        Logger.Info("Autoguider Assistant: PHD2 (process " + candidate.Id + ") is not the one on port " + port + ", leaving it open.");
                        candidate.Dispose();
                        continue;
                    }

                    try {
                        int parentId = ProcessTools.GetParentProcessId(candidate.Id);
                        if (parentId == ownProcessId && candidate.StartTime >= ninaStart) {
                            target = candidate;
                            continue;
                        }
                        Logger.Info("Autoguider Assistant: PHD2 (process " + candidate.Id + ") is on port " + port + " but was not started by this NINA, leaving it open.");
                    } catch (Exception ex) {
                        // If it can not be proven that NINA started it, it is left open.
                        Logger.Warning("Autoguider Assistant: could not check PHD2 (process " + candidate.Id + "), leaving it open: " + ex.Message);
                    }
                    candidate.Dispose();
                }

                if (target == null) {
                    Logger.Info("Autoguider Assistant: the process listening on port " + port + " is not a PHD2 that this NINA started, so nothing is closed.");
                    return;
                }

                Logger.Info("Autoguider Assistant: closing PHD2 (process " + target.Id + "), because NINA started it and it is the one on port " + port + ".");

                var toClose = target;
                target = null;
                ProcessTools.AskToClose(toClose, "PHD2");   // also disposes the process object
            } catch (Exception ex) {
                Logger.Error(ex);
                target?.Dispose();
            }
        }

        // The PHD2 server address and port are the ones in the NINA profile, the same ones NINA connects to.
        // Returns false (and the plugin leaves PHD2 alone) if the address is not this computer.
        private bool TryGetPhd2Server(out IPAddress address, out int port) {
            address = null;
            port = 0;
            try {
                var settings = profileService.ActiveProfile.GuiderSettings;
                string host = settings.PHD2ServerUrl;
                port = settings.PHD2ServerPort;

                if (string.IsNullOrWhiteSpace(host)) {
                    Logger.Warning("Autoguider Assistant: the NINA profile has no PHD2 server address. PHD2 is left alone.");
                    return false;
                }

                // Resolved the same way NINA resolves it when it connects to PHD2
                address = ResolveAddress(host);

                if (!IsThisComputer(address)) {
                    Logger.Info("Autoguider Assistant: the PHD2 server address in the NINA profile (" + host + ") is not this computer. PHD2 is left alone.");
                    return false;
                }
                return true;
            } catch (Exception ex) {
                Logger.Warning("Autoguider Assistant: could not read the PHD2 server address from the NINA profile. PHD2 is left alone: " + ex.Message);
                return false;
            }
        }

        // An IP address stays as it is, a name is looked up (IPv4), like NINA does it.
        private static IPAddress ResolveAddress(string host) {
            host = host.Trim();
            if (IPAddress.TryParse(host, out var ip)) {
                return ip;
            }
            return Dns.GetHostEntry(host, AddressFamily.InterNetwork).AddressList[0];
        }

        private static bool IsThisComputer(IPAddress address) {
            if (IPAddress.IsLoopback(address)) {
                return true;
            }
            foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces()) {
                foreach (var unicast in networkInterface.GetIPProperties().UnicastAddresses) {
                    if (unicast.Address.Equals(address)) {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
