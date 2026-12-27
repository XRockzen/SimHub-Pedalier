using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Newtonsoft.Json;
using IOPath = System.IO.Path;

namespace User.PedalierDIY
{
    /// <summary>
    /// Page du plugin dans SimHub. Toute la logique (calibration, courbes, filtres) est dans le
    /// pédalier : cette page lit et écrit ses réglages, lance les calibrations et affiche le direct.
    ///
    /// _device = dernier état connu du pédalier, _draft = état affiché et modifié ici.
    /// Une modification part aussitôt en RAM du pédalier ; seul « Enregistrer » écrit l'EEPROM.
    /// La mise en page est dans PedalierPages.cs.
    /// </summary>
    internal sealed partial class PedalierControl : UserControl
    {
        private readonly PedalierPlugin _plugin;
        private PedalConfig _draft, _device;
        private bool _busy, _unsaved, _suppress, _diagInFlight, _visible, _userCheck;
        private LiveData _lastLive;
        private LinkState _lastState = LinkState.Disconnected;
        private readonly List<Action> _refreshers = new List<Action>();
        private readonly DispatcherTimer _tick, _pushTimer, _diagTimer;

        private DateTime _peakUntil;
        private bool _peakActive;
        private int _peakValue;

        public PedalierControl(PedalierPlugin plugin)
        {
            _plugin = plugin;
            Content = BuildLayout();

            // État de la liaison : 10 fois par seconde suffit. Le direct, lui, est redessiné à
            // chaque image de l'écran (OnFrame), et seulement quand une nouvelle mesure est arrivée.
            _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _tick.Tick += (s, e) => OnTick();
            _pushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _pushTimer.Tick += (s, e) => { _pushTimer.Stop(); PushDraft(); };
            _diagTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _diagTimer.Tick += (s, e) => PollDiag();

            Loaded += (s, e) =>
            {
                if (_visible) return;
                _tick.Start();
                _diagTimer.Start();
                CompositionTarget.Rendering += OnFrame;
                _visible = true;
                UpdateStreamRate();
            };
            Unloaded += (s, e) =>
            {
                if (!_visible) return;
                _tick.Stop();
                _diagTimer.Stop();
                CompositionTarget.Rendering -= OnFrame;
                _visible = false;
                UpdateStreamRate();
            };
            Updater.Changed += () => Dispatcher.BeginInvoke(new Action(RefreshUpdateUi));
            RefreshProfiles();
            FillUi();
            RefreshLinkUi();
            RefreshUpdateUi();
        }

        private PedalLink Link { get { return _plugin.Link; } }

        // ═══════════════════════════ Rafraîchissement ═══════════════════════════

        /// <summary>Recopie _draft dans tous les contrôles, sans déclencher d'envoi.</summary>
        private void FillUi()
        {
            _suppress = true;
            foreach (var r in _refreshers) r();
            _suppress = false;
            RebuildLinRows();
            ShowTare();
            UpdatePages();
            UpdateButtons();
        }

        private void ShowCurveShape(int a)
        {
            bool was = _suppress;
            _suppress = true;
            int p = _draft == null ? -1 : Curves.Match(_draft.Axis(a).Curve);
            _curveShape[a].SelectedIndex = p >= 0 || _draft == null ? p : Curves.Names.Length;
            _suppress = was;
        }

        private void ShowTare()
        {
            bool on = _draft != null && _draft.TareBand > 0;
            _tareSwitch.IsChecked = on;
            _tareMenu.Text = _draft == null ? "" : _tareWord.Text = on ? "Activé" : "Désactivé";
            _tareMenu.Foreground = on ? Ui.Green : Ui.Muted;
            _tareCard.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateButtons()
        {
            _saveLine.Visibility = Ready ? Visibility.Visible : Visibility.Collapsed;
            _saveBtn.IsEnabled = _undoBtn.IsEnabled = !_busy;
            Ui.SetOn(_saveBtn, _unsaved);
            _unsavedLbl.Visibility = _unsaved ? Visibility.Visible : Visibility.Collapsed;
            _factoryBtn.IsEnabled = Ready && !_busy;
            _factoryBtn.ToolTip = Ready ? "La calibration est remise à zéro elle aussi" : "Branchez d'abord le pédalier";
            _peakBtn.IsEnabled = !_busy && !_peakActive;
        }

        private void OnTick()
        {
            var st = Link.State;
            if (st != _lastState)
            {
                _lastState = st;
                // Pendant une mise à jour du firmware, c'est elle qui relit les réglages à la fin
                if (st == LinkState.Connected && !_busy) ReloadFromDevice();
                UpdatePages();
                UpdateButtons();
                RefreshUpdateUi();
            }
            RefreshLinkUi();
        }

        /// <summary>État de la liaison : point et mot en haut, détail dans la page Connexion.</summary>
        private void RefreshLinkUi()
        {
            var st = Link.State;
            bool on = st == LinkState.Connected;
            _dot.Fill = on ? Ui.Green : Link.WantConnected ? Ui.Amber : Ui.Faint;
            _status.Text = on ? "Pédalier connecté" : Link.WantConnected ? "Recherche du pédalier…" : "Connexion coupée";
            _statusLine.ToolTip = on ? Link.PortName + " · firmware " + Link.Firmware : null;
            _connectSwitch.IsChecked = Link.WantConnected;
            _linkInfo.Text = on ? "Connecté sur " + Link.PortName
                           : !Link.WantConnected ? "Coupée"
                           : Link.LastError != null ? "⚠ " + Link.LastError : "Recherche…";
            _linkInfo.Foreground = !on && Link.WantConnected && Link.LastError != null ? Ui.Amber : Ui.Muted;

            var d = Link.Live;
            bool bad = on && _lastLive != null && !ReferenceEquals(d, LiveData.Empty) && (!d.AccOk || !d.BrkOk || d.MagnetWarning);
            _stateMenu.Text = !on ? "" : bad ? "À vérifier" : "OK";
            _stateMenu.Foreground = bad ? Ui.Amber : Ui.Green;
        }

        /// <summary>
        /// Flux rapide (100 mesures/s) seulement quand un écran qui montre la pédale en direct est
        /// affiché ; partout ailleurs, flux de repos (30/s) pour les propriétés SimHub.
        /// </summary>
        private void UpdateStreamRate()
        {
            bool fast = _visible && (_peakActive || Shown(_livePage) || Shown(_axisPage[0]) || Shown(_axisPage[1]) || Shown(_coursePage) || Shown(_linPage));
            Link.SetStreamRate(fast ? PedalLink.FastStreamHz : PedalLink.IdleStreamHz);
        }

        /// <summary>Appelé à chaque image de l'écran : ne redessine que si une mesure est arrivée.</summary>
        private void OnFrame(object sender, EventArgs e)
        {
            var d = Link.Live;
            if (ReferenceEquals(d, _lastLive)) return;
            _lastLive = d;
            UpdateLive(d);
        }

        private void UpdateLive(LiveData d)
        {
            // Liaison ouverte mais première mesure pas encore reçue : rien à afficher, et surtout pas une panne
            bool live = Ready && !ReferenceEquals(d, LiveData.Empty);
            for (int a = 0; a < 2; a++)
            {
                bool ok = live && (a == 0 ? d.AccOk : d.BrkOk);
                int raw = a == 0 ? d.AccRaw : d.BrkRaw;
                double cal = (a == 0 ? d.AccCal : d.BrkCal) / 10000.0, sent = (a == 0 ? d.AccOut : d.BrkOut) / 4095.0;
                string pct = ok ? Ui.Pct(sent) : "—";
                _menuPct[a].Text = live ? pct : "";
                if (Shown(_livePage))
                {
                    _livePct[a].Text = pct;
                    _liveGauge[a].Set(ok ? sent : 0);
                    _liveDetail[a].Text = "Position " + (ok ? Ui.Pct(cal) : "—") + "  ·  Capteur " + (ok ? Ui.Num(raw) : "—");
                    string warn = !live || (ok && !(a == 0 && d.MagnetWarning)) ? "" : !ok
                        ? "⚠ Capteur muet : la pédale envoie 0 %. Vérifiez son câble."
                        : "⚠ Aimant mal placé : la mesure peut être instable. Voyez Pédalier, page État.";
                    _liveWarn[a].Text = warn;
                    _liveWarn[a].Visibility = warn.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                }
                if (Shown(_axisPage[a]))
                {
                    _pagePct[a].Text = pct;
                    _curves[a].SetLive(ok ? cal : double.NaN, sent);
                }
                if (Shown(_coursePage))
                {
                    double pos = ok ? RawFraction(a, raw) : 0;
                    _calGauge[a].Set(pos);
                    _calPct[a].Text = ok ? Ui.Pct(pos) : "—";
                }
                if (a == 0 && Shown(_linPage)) _linNow.Text = ok ? Ui.Pct(RawFraction(0, raw)) : "—";
            }

            if (_peakActive)
            {
                if (!live) { StopPeak(""); return; }
                if (Math.Abs((long)d.BrkRaw - _draft.Brk.Min) > Math.Abs((long)_peakValue - _draft.Brk.Min)) _peakValue = d.BrkRaw;
                double left = (_peakUntil - DateTime.Now).TotalSeconds;
                if (left > 0) _peakInfo.Text = "Appuyez fort… " + left.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "\u00A0s";
                else FinishPeak();
            }
        }

        // ═══════════════════════════ Messages ═══════════════════════════

        /// <summary>Ce qui se passe, ou un mot discret quand c'est fait.</summary>
        private void Say(string text) { _msg.Text = text; _msg.Foreground = Ui.Muted; _msg.ToolTip = null; }

        /// <summary>Un problème : ce qui se passe, et quoi faire.</summary>
        private void Warn(string text) { _msg.Text = "⚠ " + text; _msg.Foreground = Ui.Amber; _msg.ToolTip = text; }

        private static bool Ask(string question)
        {
            return MessageBox.Show(question, "Pédalier DIY", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        // ═══════════════════════════ Échanges avec le pédalier ═══════════════════════════

        /// <summary>
        /// Lance "work" hors du fil de l'interface (les commandes série attendent leur réponse).
        /// work renvoie null si tout va bien, sinon le message d'erreur.
        /// </summary>
        private void Run(string busyMsg, Func<string> work, Action after)
        {
            if (_busy) { Warn("Une opération est en cours. Réessayez dans un instant."); return; }
            if (Link.State != LinkState.Connected) { Warn("Aucun pédalier connecté. Branchez-le en USB."); return; }
            _busy = true;
            if (busyMsg != null) Say(busyMsg);
            UpdateButtons();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err;
                try { err = work(); }
                catch (Exception e) { err = e.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _busy = false;
                    if (err != null) Warn(err);
                    else if (after != null) after();
                    UpdateButtons();
                }));
            });
        }

        /// <summary>Commande simple (fil de fond). Renvoie null si OK, sinon une phrase à afficher.</summary>
        private string Cmd(string c, int timeout = 1500)
        {
            var r = Link.Request(c, timeout);
            if (r.Ok) return null;
            SimHub.Logging.Current.Warn("[PedalierDIY] " + c + " : " + r.Error);
            return r.Final == null ? "Le pédalier ne répond pas. Débranchez-le, rebranchez-le et réessayez."
                 : r.Error == "CAPTEUR" || r.Error.StartsWith("CAL CAPTEUR") ? "Capteur muet : relevé impossible. Vérifiez son câble."
                 : "Réglage refusé par le pédalier (" + r.Error + "). Rien n'a été changé.";
        }

        private string SendAll(List<string> cmds)
        {
            foreach (var c in cmds)
            {
                var e = Cmd(c, c.Contains(" SPS ") ? 3000 : 1500);
                if (e != null) return e;
            }
            return null;
        }

        /// <summary>Lit toute la configuration du pédalier (fil de fond).</summary>
        private PedalConfig ReadConfig(out string err)
        {
            var r = Link.Request("GET", 2000);
            if (!r.Ok) { err = "Lecture des réglages impossible. Débranchez le pédalier, rebranchez-le et réessayez."; return null; }
            var c = new PedalConfig();
            foreach (var l in r.Lines) c.ApplyLine(l);
            err = null;
            return c;
        }

        /// <summary>Affiche une configuration qui vient d'être lue dans le pédalier.</summary>
        private void Adopt(PedalConfig cfg, bool unsaved)
        {
            _device = cfg;
            _draft = cfg.Clone();
            _unsaved = unsaved;
            FillUi();
        }

        private void ReloadFromDevice(string doneMsg = "")
        {
            PedalConfig cfg = null;
            Run(null, () => { string e; cfg = ReadConfig(out e); return e; }, () => { Adopt(cfg, false); Say(doneMsg); });
        }

        private void OnEdited()
        {
            if (_draft == null) return;
            _unsaved = true;
            _pushTimer.Stop();
            _pushTimer.Start();
            UpdateButtons();
        }

        /// <summary>Envoie au pédalier (RAM) ce qui diffère entre _draft et _device.</summary>
        private void PushDraft()
        {
            if (!Ready || _device == null) return;
            if (_busy) { _pushTimer.Stop(); _pushTimer.Start(); return; }   // on réessaie juste après
            var draft = _draft.Clone();
            var cmds = draft.DiffCommands(_device);
            if (cmds.Count == 0) return;
            Run(null, () => SendAll(cmds), () => { _device = draft; Say(""); });
        }

        private void SaveToDevice()
        {
            if (!Ready) return;
            _pushTimer.Stop();
            var draft = _draft.Clone();
            var cmds = draft.DiffCommands(_device);
            Run("Enregistrement…", () => SendAll(cmds) ?? Cmd("SAVE", 3000), () =>
            {
                _device = draft;
                // Un réglage changé pendant l'écriture n'est pas dans ce qui vient d'être enregistré
                _unsaved = _draft.DiffCommands(draft).Count > 0;
                if (_unsaved) OnEdited();
                Say("Enregistré dans le pédalier.");
            });
        }

        private void UndoChanges()
        {
            _pushTimer.Stop();
            PedalConfig cfg = null;
            bool nothing = false;
            Run("Retour aux réglages enregistrés…", () =>
            {
                nothing = !Link.Request("LOAD", 2000).Ok;
                string e;
                cfg = ReadConfig(out e);
                return e;
            }, () =>
            {
                Adopt(cfg, nothing);
                if (nothing) Warn("Rien n'est encore enregistré dans le pédalier : ses réglages actuels sont gardés.");
                else Say("Réglages enregistrés rétablis.");
            });
        }

        private void FactoryReset()
        {
            if (!Ask("Rétablir les réglages d'usine du pédalier ?\n\nLa calibration, les courbes et les filtres sont remplacés. Les réglages enregistrés restent récupérables avec « Annuler » tant que vous n'enregistrez pas.")) return;
            _pushTimer.Stop();
            PedalConfig cfg = null;
            Run("Réglages d'usine…", () =>
            {
                var e = Cmd("FACTORY");
                if (e == null) cfg = ReadConfig(out e);
                return e;
            }, () => { Adopt(cfg, true); Say("Réglages d'usine rétablis. Recalibrez les pédales."); });
        }

        // ─── Connexion ───

        private void FillPorts()
        {
            _suppress = true;
            _portBox.Items.Clear();
            _portBox.Items.Add("Automatique");
            string[] names;
            try { names = SerialPort.GetPortNames(); } catch { names = new string[0]; }
            foreach (var n in names.Distinct().OrderBy(n => n.Length).ThenBy(n => n)) _portBox.Items.Add(n);
            var pref = _plugin.Settings.Port;
            if (pref != "AUTO" && !_portBox.Items.Contains(pref)) _portBox.Items.Add(pref);
            _portBox.SelectedItem = pref == "AUTO" ? "Automatique" : pref;
            _suppress = false;
        }

        private void ChoosePort()
        {
            if (_suppress || _portBox.SelectedItem == null) return;
            var p = _portBox.SelectedIndex == 0 ? "AUTO" : (string)_portBox.SelectedItem;
            _plugin.Settings.Port = p;
            Link.PreferredPort = p;
            _plugin.SaveSettings();
        }

        private void SetConnected(bool on)
        {
            if (on) Link.WantConnected = true;
            else Link.Disconnect();
            _plugin.Settings.AutoConnect = on;
            _plugin.SaveSettings();
            UpdatePages();
            RefreshLinkUi();
        }

        // ─── Calibration ───

        /// <summary>
        /// Envoie une commande de relevé (moyenne de 250 ms dans le pédalier), puis relit la config.
        /// Les réglages en cours d'édition sont conservés ; seules calibration et linéarisation sont reprises.
        /// </summary>
        private void CalCommands(string what, string command)
        {
            PedalConfig cfg = null;
            Run("Relevé en cours, ne bougez plus…", () =>
            {
                var e = Cmd(command, 3000);
                if (e == null) cfg = ReadConfig(out e);
                return e;
            }, () =>
            {
                _device = cfg;
                _draft = _draft.WithHardwareOf(cfg);
                _unsaved = true;
                FillUi();
                Say(what == null ? "" : what + " : relevé fait.");
                if (_draft.DiffCommands(_device).Count > 0) OnEdited();
            });
        }

        private void NewLinTable()
        {
            CalCommands(null, "LIN " + (_linCount.SelectedIndex + 2));
        }

        private void StartPeak()
        {
            if (!Ready) return;
            _peakValue = _draft.Brk.Min;
            _peakUntil = DateTime.Now.AddSeconds(3);
            _peakActive = true;
            UpdateButtons();
            UpdateStreamRate();    // l'appui se lit sur le flux : rapide pendant la mesure
        }

        private void StopPeak(string info)
        {
            _peakActive = false;
            _peakInfo.Text = info;
            UpdateButtons();
            UpdateStreamRate();
        }

        private void FinishPeak()
        {
            long span = Math.Abs((long)_peakValue - _draft.Brk.Min);
            if (span < 20000) { StopPeak("⚠ Appui trop faible, rien n'a changé."); return; }
            StopPeak("");
            _draft.Brk.Max = _peakValue;
            FillUi();
            OnEdited();
            Say("Force maximale : relevé fait.");
        }

        private void ApplyPreset(int a, int preset)
        {
            _draft.Axis(a).Curve = Curves.Preset(preset);
            _curves[a].Curve = _draft.Axis(a).Curve;
            OnEdited();
        }

        // ─── Mises à jour ───

        private void CheckUpdates()
        {
            _userCheck = true;
            Updater.Dismissed = false;
            Say("Vérification…");
            Updater.CheckInBackground();
        }

        private void RefreshUpdateUi()
        {
            var latest = Updater.Latest;
            bool connected = Link.State == LinkState.Connected;
            bool plugin = Updater.PluginUpdateAvailable;
            bool firmware = connected && Updater.FirmwareUpdateAvailable(Link.Firmware);
            var pending = Updater.PendingRestartVersion;

            _version.Text = "Pédalier DIY " + Updater.Format(Updater.CurrentVersion);
            _updateMenu.Text = pending != null ? "À redémarrer" : plugin && firmware ? "2 nouvelles" : plugin || firmware ? "1 nouvelle" : "";

            Button pluginBtn = null, fwBtn = null;
            if (plugin) pluginBtn = Ui.SmallButton("Installer", InstallPlugin);
            if (connected && latest != null && latest.FirmwareAsset != null)
            {
                fwBtn = Ui.SmallButton(firmware ? "Installer" : "Réinstaller", FlashFirmware);
                // Plugin d'abord : un nouveau firmware peut avoir besoin du nouveau plugin
                fwBtn.IsEnabled = !_busy && !plugin && pending == null;
                if (!fwBtn.IsEnabled) fwBtn.ToolTip = _busy ? "Une opération est en cours" : "Mettez d'abord le plugin à jour";
            }
            _versionTable.Clear();
            Action<string, string, Version, bool, Button> row = (name, have, published, newer, btn) =>
            {
                if (btn != null) { btn.HorizontalAlignment = HorizontalAlignment.Right; Ui.SetOn(btn, newer); }
                _versionTable.Add(Ui.T(name), Ui.T(have, 13, Ui.Muted), Ui.T(published == null ? "—" : Updater.Format(published), 13, newer ? Ui.Text : Ui.Muted, newer ? FontWeights.SemiBold : FontWeights.Normal), btn);
            };
            row("Plugin SimHub", Updater.Format(pending ?? Updater.CurrentVersion), latest == null ? null : latest.PluginVersion, plugin, pluginBtn);
            row("Pédalier", connected ? Link.Firmware : "—", latest == null ? null : latest.FirmwareVersion, firmware, fwBtn);

            string status = Updater.Checking ? "Vérification…"
                          : Updater.LastError != null ? "⚠ Vérification impossible. Vérifiez votre connexion Internet."
                          : pending != null ? "Redémarrez SimHub pour utiliser le plugin " + Updater.Format(pending) + "."
                          : latest == null ? "" : plugin || firmware ? (Updater.Dismissed ? latest.Notes : "")
                          : connected ? "Tout est à jour." : "Le plugin est à jour. Branchez le pédalier pour vérifier le sien.";
            _updStatus.Text = status;
            _updStatus.Foreground = Updater.LastError != null && !Updater.Checking ? Ui.Amber : Ui.Muted;
            _updStatus.ToolTip = Updater.LastError;
            if (_userCheck && !Updater.Checking)
            {
                _userCheck = false;
                if (Updater.LastError != null) Warn("Vérification impossible. Vérifiez votre connexion Internet.");
                else Say(plugin || firmware ? "" : status);
            }

            if (pending != null) ShowBanner("Redémarrez SimHub pour utiliser le plugin " + Updater.Format(pending), "", null);
            else if (Updater.Dismissed) _banner.Visibility = Visibility.Collapsed;
            else if (plugin) ShowBanner("Plugin " + Updater.Format(latest.PluginVersion) + " disponible", latest.Notes, "Installer");
            else if (firmware) ShowBanner("Firmware " + Updater.Format(latest.FirmwareVersion) + " disponible pour le pédalier", latest.Notes, "Mettre à jour le pédalier");
            else _banner.Visibility = Visibility.Collapsed;
            _bannerAction.IsEnabled = !_busy;
        }

        private void ShowBanner(string title, string notes, string action)
        {
            _bannerTitle.Text = title;
            _bannerNotes.Text = notes;
            _bannerNotes.Visibility = notes.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _bannerAction.Content = action ?? "";
            _bannerAction.Visibility = _bannerLater.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
            _banner.Visibility = Visibility.Visible;
        }

        private void BannerAction()
        {
            if (Updater.PluginUpdateAvailable) InstallPlugin(); else FlashFirmware();
        }

        private void InstallPlugin()
        {
            if (_busy) return;
            _busy = true;
            Say("Téléchargement du plugin…");
            UpdateButtons();
            RefreshUpdateUi();
            Updater.InstallPluginInBackground(err => Dispatcher.BeginInvoke(new Action(() =>
            {
                _busy = false;
                if (err != null) Warn("Mise à jour du plugin impossible : " + err);
                else Say("");
                UpdateButtons();
                RefreshUpdateUi();
            })));
        }

        private void FlashFirmware()
        {
            var latest = Updater.Latest;
            if (latest == null || latest.FirmwareAsset == null || Link.State != LinkState.Connected) return;
            if (_busy) { Warn("Une opération est en cours. Réessayez dans un instant."); return; }
            if (!Ask("Installer le firmware " + Updater.Format(latest.FirmwareVersion) + " dans le pédalier ?\n\n"
                    + "Comptez une vingtaine de secondes, sans débrancher le pédalier. Vos réglages enregistrés sont conservés.")) return;
            _pushTimer.Stop();
            _busy = true;
            UpdateButtons();
            RefreshUpdateUi();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err;
                try
                {
                    // Sauvegarde des réglages actuels : renvoyés si le nouveau firmware repart sur ses valeurs d'usine
                    string e;
                    var backup = ReadConfig(out e);
                    if (backup != null)
                    {
                        Directory.CreateDirectory(_plugin.DataDir);
                        File.WriteAllText(IOPath.Combine(_plugin.DataDir, "sauvegarde_avant_maj_firmware.json"), JsonConvert.SerializeObject(backup, Formatting.Indented));
                    }
                    err = Updater.FlashFirmware(Link, backup, p => Dispatcher.BeginInvoke(new Action(() => Say(p))));
                }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _busy = false;
                    UpdateButtons();
                    RefreshUpdateUi();
                    if (Link.State == LinkState.Connected && err == null) ReloadFromDevice("Firmware " + Link.Firmware + " installé dans le pédalier.");
                    else
                    {
                        if (Link.State == LinkState.Connected) ReloadFromDevice();
                        Warn(err ?? "Le pédalier ne répond pas encore. Débranchez-le et rebranchez-le.");
                    }
                }));
            });
        }

        // ─── État ───

        private void PollDiag()
        {
            if (!Shown(_statePage) || _diagInFlight || Link.State != LinkState.Connected) return;
            _diagInFlight = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var r = Link.Request("DIAG", 1500);
                Dispatcher.BeginInvoke(new Action(() => { _diagInFlight = false; ShowDiag(r.Final); }));
            });
        }

        private void ShowDiag(string line)
        {
            if (line == null || !line.StartsWith("DIAG ")) return;
            var kv = new Dictionary<string, string>();
            foreach (var tok in line.Substring(5).Split(' '))
            {
                int i = tok.IndexOf('=');
                if (i > 0) kv[tok.Substring(0, i)] = tok.Substring(i + 1);
            }
            Func<string, string> get = k => { string v; return kv.TryGetValue(k, out v) ? v : ""; };
            Func<string, int> num = k => { int n; return int.TryParse(get(k), out n) ? n : 0; };
            bool acc = get("ACC_OK") == "1", brk = get("BRK_OK") == "1";
            string magnet = get("AIMANT");

            // Seulement ce qui ne va pas, avec quoi faire
            var issues = new List<string>();
            if (magnet == "ABSENT") issues.Add("Aimant introuvable : l'accélérateur envoie 0 %. Vérifiez qu'il est bien face au capteur.");
            else if (!acc) issues.Add("Accélérateur muet : il envoie 0 %. Vérifiez son câble.");
            if (magnet == "FAIBLE") issues.Add("Aimant trop loin du capteur de l'accélérateur. Rapprochez-le.");
            if (magnet == "FORT") issues.Add("Aimant trop près du capteur de l'accélérateur. Éloignez-le.");
            if (!brk) issues.Add("Frein muet : il envoie 0 %. Vérifiez son câble.");
            if (num("ERR_ACC") > 0) issues.Add(Ui.Count(num("ERR_ACC"), "lecture ratée", "lectures ratées") + " sur l'accélérateur depuis l'allumage. Si ce nombre augmente, vérifiez son câble.");
            if (num("ERR_BRK") > 0) issues.Add(Ui.Count(num("ERR_BRK"), "coupure", "coupures") + " du frein depuis l'allumage. Si ce nombre augmente, vérifiez son câble.");
            if (get("LIN_OK") == "0") issues.Add("Linéarisation ignorée : ses positions ne se suivent pas. Refaites les relevés.");
            if (get("SRC") == "USINE") issues.Add("Réglages d'usine : rien n'est encore enregistré dans ce pédalier.");
            _issues.Children.Clear();
            if (issues.Count > 0)
            {
                var card = new StackPanel();
                foreach (var t in issues)
                {
                    var b = Ui.T("⚠ " + t, 13, Ui.Amber);
                    b.TextWrapping = TextWrapping.Wrap;
                    b.Margin = new Thickness(0, 3, 0, 3);
                    card.Children.Add(b);
                }
                _issues.Children.Add(Ui.Card(card));
            }

            _sensorTable.Clear();
            Action<string, bool, bool, string> sensor = (name, ok, good, hz) => _sensorTable.Add(Ui.T(name),
                Ui.T(ok ? good ? "OK" : "À vérifier" : "Muet", 13, good ? Ui.Green : Ui.Amber), Ui.T(ok ? Ui.Num(num(hz)) : "—", 13, Ui.Muted));
            sensor("Accélérateur", acc, acc && magnet == "OK", "ACC_HZ");
            sensor("Frein", brk, brk, "BRK_HZ");

            _measureTable.Clear();
            Action<string, string> add = (name, value) => _measureTable.Add(Ui.T(name, 13, Ui.Muted), Ui.T(value));
            add("Champ de l'aimant", Ui.Num(num("MAG")));
            add("Gain du capteur de l'accélérateur", Ui.Num(num("AGC")) + " sur 255");
            add("Lectures ratées de l'accélérateur", Ui.Num(num("ERR_ACC")));
            add("Coupures du frein", Ui.Num(num("ERR_BRK")));
            add("Recalages automatiques du zéro du frein", Ui.Num(num("TARES")));
            add("Allumé depuis", Duration(num("UPTIME")));
            add("Liaison", Link.PortName + " · " + Ui.Num(Link.StreamHz) + " mesures par seconde");
            add("Firmware", get("FW") + " · réglages au format " + get("CFG"));
            if (num("BURN") > 0) add("Écritures définitives dans le capteur", Ui.Num(num("BURN")) + " sur 3");
        }

        private static string Duration(int s)
        {
            if (s < 60) return "moins d'une minute";
            return s < 3600 ? Ui.Unit(s / 60, 0, "min") : s / 3600 + "\u00A0h\u00A0" + (s / 60 % 60).ToString("00");
        }

        // ─── Profils ───

        private string ProfileDir
        {
            get
            {
                var dir = IOPath.Combine(_plugin.DataDir, "Profils");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private string ProfilePath(string name) { return IOPath.Combine(ProfileDir, name + ".json"); }

        private void RefreshProfiles()
        {
            _profileTable.Clear();
            try
            {
                foreach (var f in Directory.GetFiles(ProfileDir, "*.json").OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase))
                {
                    var name = IOPath.GetFileNameWithoutExtension(f);
                    var title = Ui.T(name);
                    title.ToolTip = name;
                    var btns = Ui.Side(Ui.SmallButton("Charger", () => ApplyProfileFile(ProfilePath(name), name)),
                                       Ui.SmallButton("Exporter…", () => ExportProfile(name)),
                                       Ui.SmallButton("Supprimer…", () => DeleteProfile(name)));
                    ((Button)btns.Children[2]).Margin = new Thickness(0);
                    btns.HorizontalAlignment = HorizontalAlignment.Right;
                    btns.VerticalAlignment = VerticalAlignment.Center;
                    var row = _profileTable.Add(title, Ui.T(Ago(File.GetLastWriteTime(f)), 13, Ui.Muted), btns);
                    row.MouseEnter += (s, e) => row.Background = Ui.Hover;
                    row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                }
            }
            catch (Exception e) { Warn("Profils illisibles : " + e.Message); }
            int n = _profileTable.Count;
            _profileMenu.Text = n == 0 ? "" : n.ToString();
            _profileTable.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
            _profileEmpty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateProfileButton();
        }

        private static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "à l'instant";
            if (d.TotalHours < 1) return "il y a " + Ui.Unit((int)d.TotalMinutes, 0, "min");
            if (d.TotalHours < 24) return "il y a " + Ui.Unit((int)d.TotalHours, 0, "h");
            return t.ToString("dd/MM/yy HH:mm", Ui.Fr);
        }

        private static string SafeName(string name)
        {
            foreach (var c in IOPath.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        private void UpdateProfileButton()
        {
            var name = SafeName(_profileName.Text);
            bool exists = name.Length > 0 && File.Exists(ProfilePath(name));
            _profileSave.Content = exists ? "Remplacer" : "Enregistrer";
            _profileSave.IsEnabled = name.Length > 0;
            _profileSave.ToolTip = name.Length > 0 ? null : "Donnez d'abord un nom au profil";
        }

        private void SaveProfile()
        {
            var name = SafeName(_profileName.Text);
            if (_draft == null || name.Length == 0) return;
            try { File.WriteAllText(ProfilePath(name), JsonConvert.SerializeObject(_draft, Formatting.Indented)); }
            catch (Exception e) { Warn("Profil non enregistré : " + e.Message); return; }
            _profileName.Text = "";
            RefreshProfiles();
            Say("Profil « " + name + " » enregistré.");
        }

        private void ApplyProfileFile(string path, string label)
        {
            if (_draft == null) return;
            PedalConfig p;
            try { p = JsonConvert.DeserializeObject<PedalConfig>(File.ReadAllText(path)); }
            catch (Exception) { p = null; }
            if (p == null || p.Acc == null || p.Brk == null || p.Acc.Curve == null || p.Brk.Curve == null
                || p.Acc.Curve.Length != 11 || p.Brk.Curve.Length != 11) { Warn("« " + label + " » n'est pas un profil de pédalier lisible."); return; }
            _draft = p.WithHardwareOf(_draft);
            FillUi();
            OnEdited();
            Say("Profil « " + label + " » chargé.");
        }

        private void DeleteProfile(string name)
        {
            if (!Ask("Supprimer le profil « " + name + " » de ce PC ?\n\nLes réglages du pédalier ne changent pas.")) return;
            try { File.Delete(ProfilePath(name)); }
            catch (Exception e) { Warn("Profil non supprimé : " + e.Message); return; }
            RefreshProfiles();
            Say("Profil « " + name + " » supprimé.");
        }

        private void ExportProfile(string name)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Profil pédalier (*.json)|*.json", FileName = name };
            if (dlg.ShowDialog() != true) return;
            try { File.Copy(ProfilePath(name), dlg.FileName, true); }
            catch (Exception e) { Warn("Export impossible : " + e.Message); return; }
            Say("Profil « " + name + " » exporté.");
        }

        private void ImportProfile()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Profil pédalier (*.json)|*.json" };
            if (dlg.ShowDialog() != true) return;
            var name = SafeName(IOPath.GetFileNameWithoutExtension(dlg.FileName));
            var dest = ProfilePath(name);
            if (!string.Equals(IOPath.GetFullPath(dlg.FileName), IOPath.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(dest) && !Ask("Remplacer le profil « " + name + " » qui existe déjà sur ce PC ?")) return;
                try { File.Copy(dlg.FileName, dest, true); }
                catch (Exception e) { Warn("Import impossible : " + e.Message); return; }
            }
            RefreshProfiles();
            ApplyProfileFile(dest, name);
        }

        // ─── Outils ───

        private static int AngleDelta(int a, int b)
        {
            int d = a - b;
            if (d > 2048) d -= 4096;
            if (d < -2048) d += 4096;
            return d;
        }

        /// <summary>Position brute entre le 0 % et le 100 % calibrés.</summary>
        private double RawFraction(int axis, int raw)
        {
            var c = _draft.Axis(axis);
            double span = axis == 0 ? AngleDelta(c.Max, c.Min) : (double)c.Max - c.Min;
            if (span == 0) return 0;
            double d = axis == 0 ? AngleDelta(raw, c.Min) : (double)raw - c.Min;
            return d / span;
        }
    }
}
