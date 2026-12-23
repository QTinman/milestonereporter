using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace XProtectCameraAudit.Gui
{
    /// <summary>
    /// The window over the command line's options. It builds the same arguments a
    /// technician would type and hands them to <see cref="AuditOptions.Parse"/>, so
    /// both ways in share one set of rules; the run's console output shows in the log.
    /// </summary>
    sealed class MainForm : Form
    {
        readonly TextBox _server = new TextBox();
        readonly ComboBox _auth = new ComboBox();
        readonly TextBox _user = new TextBox();
        readonly TextBox _password = new TextBox();
        readonly CheckBox _trustAny = new CheckBox();
        readonly TextBox _customer = new TextBox();
        readonly TextBox _output = new TextBox();
        readonly TextBox _recorders = new TextBox();
        readonly TextBox _locations = new TextBox();
        readonly TextBox _switchFiles = new TextBox();
        readonly CheckBox _pdf = new CheckBox();
        readonly CheckBox _passwords = new CheckBox();
        readonly CheckBox _redact = new CheckBox();
        readonly CheckBox _perLocation = new CheckBox();
        readonly CheckBox _pagePerRecorder = new CheckBox();
        readonly CheckBox _skipSnapshots = new CheckBox();
        readonly CheckBox _health = new CheckBox();
        readonly TextBox _extra = new TextBox();
        readonly Button _run = new Button();
        readonly Button _openFolder = new Button();
        readonly Button _openReport = new Button();
        readonly Label _status = new Label();
        readonly TextBox _log = new TextBox();
        readonly ToolTip _tips = new ToolTip();

        bool _running;
        string _lastReport;

        static string SettingsPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "XProtectCameraAudit", "gui.txt");
            }
        }

        public MainForm()
        {
            Text = "Milestone skýrslur - XProtectCameraAudit";
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(780, 740);
            MinimumSize = new Size(640, 600);
            StartPosition = FormStartPosition.CenterScreen;
            // The exe's own icon (app.ico), for the title bar and the taskbar.
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(10) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Controls.Add(grid);

            _server.Text = "http://localhost";
            AddRow(grid, "Þjónn (Management Server)", _server, null,
                "Slóð á Management Server, t.d. http://localhost eða https://milestone.fyrirtaeki.is");

            _auth.DropDownStyle = ComboBoxStyle.DropDownList;
            _auth.Items.AddRange(new object[]
            {
                "Windows - núverandi notandi",
                "Windows - annar notandi",
                "Basic notandi (XProtect)"
            });
            _auth.SelectedIndex = 0;
            _auth.SelectedIndexChanged += (s, e) => UpdateEnabled();
            AddRow(grid, "Innskráning", _auth, null, null);
            AddRow(grid, "Notandi", _user, null, "Windows-notandi má vera á forminu LÉN\\notandi.");
            _password.UseSystemPasswordChar = true;
            AddRow(grid, "Lykilorð", _password, null, "Lykilorðið er ekki vistað og fer ekki á skipanalínu.");

            _trustAny.Text = "Treysta skilríkjum þjónsins án staðfestingar (aðeins til prófunar)";
            _trustAny.AutoSize = true;
            AddRow(grid, "", _trustAny, null, null);

            AddRow(grid, "Viðskiptavinur", _customer, null, "Birtist í haus skýrslunnar og í skráarnafni.");

            _output.Text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "reports");
            AddRow(grid, "Úttaksmappa", _output, MakeButton("Velja...", (s, e) => ChooseFolder()), null);

            AddRow(grid, "Upptökuþjónar", _recorders, null,
                "Autt = allir. Annars nöfn eða vélarnöfn, aðskilin með semíkommu (;).");
            AddRow(grid, "Staðsetningar", _locations, null,
                "Autt = allar. Annars device groups (nafn eða slóð), aðskilin með semíkommu (;).");
            AddRow(grid, "Rofaskrár", _switchFiles, MakeButton("Bæta við...", (s, e) => AddSwitchFiles()),
                "Útflutningur úr rofum (IP, port, MAC, VLAN). Fleiri skrár aðskildar með semíkommu (;).");

            var checks = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
            AddCheck(checks, _pdf, "PDF", "Skrifar skýrsluna líka sem PDF (þarf Edge eða Chrome).");
            AddCheck(checks, _passwords, "Lykilorð tækja (afrit tæknimanns)",
                "Lykilorð tækja fara í skýrslu og CSV í læsilegum texta. Ekki afhenda viðskiptavini.");
            AddCheck(checks, _redact, "Fela IP-tölur og notendanöfn", "Fyrir afrit sem fer til viðskiptavinar.");
            AddCheck(checks, _perLocation, "Sér skýrsla á hverja staðsetningu", null);
            AddCheck(checks, _pagePerRecorder, "Síða á hvern upptökuþjón", "Fyrir stór kerfi (500+ myndavélar).");
            AddCheck(checks, _skipSnapshots, "Sleppa myndum", "Aðeins tækjalisti, engar myndir sóttar.");
            AddCheck(checks, _health, "Ástand þjónsins",
                "Þjónustur, diskar, upptökugeymslur, leyfi, SQL og villur í atburðaskrám. Windows og SQL eru lesin sem notandinn sem keyrir forritið.");
            _health.Checked = true;
            _pdf.Checked = true;
            foreach (var box in new[] { _passwords, _redact, _perLocation, _pagePerRecorder })
                box.CheckedChanged += (s, e) => UpdateEnabled();
            AddRow(grid, "Skýrsla", checks, null, null);

            AddRow(grid, "Aukavalkostir", _extra, null,
                "Aðrir valkostir skipanalínunnar eins og þeir eru skrifaðir þar, t.d. --staleness-minutes 120");

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 6) };
            _run.Text = "Keyra";
            _run.AutoSize = true;
            _run.MinimumSize = new Size(110, 30);
            _run.Click += (s, e) => StartRun();
            _openReport.Text = "Opna skýrslu";
            _openReport.AutoSize = true;
            _openReport.MinimumSize = new Size(110, 30);
            _openReport.Enabled = false;
            _openReport.Click += (s, e) => Open(_lastReport);
            _openFolder.Text = "Opna möppu";
            _openFolder.AutoSize = true;
            _openFolder.MinimumSize = new Size(110, 30);
            _openFolder.Click += (s, e) => { if (Directory.Exists(_output.Text.Trim())) Open(_output.Text.Trim()); };
            _status.AutoSize = true;
            _status.Margin = new Padding(10, 9, 0, 0);
            buttons.Controls.AddRange(new Control[] { _run, _openReport, _openFolder, _status });
            AddRow(grid, "", buttons, null, null);

            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Both;
            _log.WordWrap = false;
            _log.Font = new Font("Consolas", 9f);
            _log.BackColor = Color.White;
            _log.Dock = DockStyle.Fill;
            _log.MaxLength = 0;
            int row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            grid.Controls.Add(_log, 0, row);
            grid.SetColumnSpan(_log, 3);

            AcceptButton = _run;
            LoadSettings();
            UpdateEnabled();

            var writer = new LogWriter(this, _log);
            Console.SetOut(writer);
            Console.SetError(writer);

            FormClosing += OnClosing;
        }

        // ---- layout helpers ----

        void AddRow(TableLayoutPanel grid, string label, Control field, Control button, string tip)
        {
            int row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var l = new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 10, 0) };
            grid.Controls.Add(l, 0, row);
            if (!(field is FlowLayoutPanel) && !(field is CheckBox)) field.Dock = DockStyle.Fill;
            grid.Controls.Add(field, 1, row);
            if (button != null) grid.Controls.Add(button, 2, row);
            else grid.SetColumnSpan(field, 2);
            if (tip != null) { _tips.SetToolTip(field, tip); _tips.SetToolTip(l, tip); }
        }

        void AddCheck(FlowLayoutPanel panel, CheckBox box, string text, string tip)
        {
            box.Text = text;
            box.AutoSize = true;
            box.Margin = new Padding(0, 2, 16, 2);
            panel.Controls.Add(box);
            if (tip != null) _tips.SetToolTip(box, tip);
        }

        static Button MakeButton(string text, EventHandler click)
        {
            var b = new Button { Text = text, AutoSize = true };
            b.Click += click;
            return b;
        }

        void UpdateEnabled()
        {
            bool credentials = _auth.SelectedIndex != 0;
            _user.Enabled = credentials && !_running;
            _password.Enabled = credentials && !_running;

            // The same pairs the command line refuses together.
            _redact.Enabled = !_passwords.Checked;
            _passwords.Enabled = !_redact.Checked;
            _pagePerRecorder.Enabled = !_perLocation.Checked;
            _perLocation.Enabled = !_pagePerRecorder.Checked;

            _run.Enabled = !_running;
        }

        void ChooseFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Mappa fyrir skýrslur" })
            {
                if (Directory.Exists(_output.Text.Trim())) dialog.SelectedPath = _output.Text.Trim();
                if (dialog.ShowDialog(this) == DialogResult.OK) _output.Text = dialog.SelectedPath;
            }
        }

        void AddSwitchFiles()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Útflutningur úr rofa",
                Filter = "CSV og texti (*.csv;*.txt)|*.csv;*.txt|Allar skrár (*.*)|*.*",
                Multiselect = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var files = SplitList(_switchFiles.Text);
                files.AddRange(dialog.FileNames.Where(f => !files.Contains(f, StringComparer.OrdinalIgnoreCase)));
                _switchFiles.Text = string.Join("; ", files);
            }
        }

        // ---- running ----

        List<string> BuildArguments()
        {
            var args = new List<string> { "--server", _server.Text.Trim() };
            switch (_auth.SelectedIndex)
            {
                case 0: args.AddRange(new[] { "--auth", "windows-current" }); break;
                case 1: args.AddRange(new[] { "--auth", "windows" }); break;
                default: args.AddRange(new[] { "--auth", "basic" }); break;
            }
            if (_auth.SelectedIndex != 0)
            {
                // Handed over in memory, within this process; never on a command line.
                args.AddRange(new[] { "--user", _user.Text.Trim(), "--password", _password.Text });
            }
            if (_trustAny.Checked) args.Add("--trust-any-cert");
            if (_customer.Text.Trim().Length > 0) args.AddRange(new[] { "--customer", _customer.Text.Trim() });
            args.AddRange(new[] { "--output", _output.Text.Trim() });
            foreach (var r in SplitList(_recorders.Text)) args.AddRange(new[] { "--recorder", r });
            foreach (var l in SplitList(_locations.Text)) args.AddRange(new[] { "--location", l });
            foreach (var f in SplitList(_switchFiles.Text)) args.AddRange(new[] { "--switch-ports", f });
            if (_pdf.Checked) args.Add("--pdf");
            if (_passwords.Checked && _passwords.Enabled) args.Add("--passwords");
            if (_redact.Checked && _redact.Enabled) args.Add("--redact");
            if (_perLocation.Checked && _perLocation.Enabled) args.Add("--per-location");
            if (_pagePerRecorder.Checked && _pagePerRecorder.Enabled) args.Add("--page-per-recorder");
            if (_skipSnapshots.Checked) args.Add("--skip-snapshots");
            if (!_health.Checked) args.Add("--no-health");
            args.AddRange(SplitCommandLine(_extra.Text));
            return args;
        }

        void StartRun()
        {
            if (_running) return;
            if (_server.Text.Trim().Length == 0) { Warn("Slóð á þjón vantar."); return; }
            if (_auth.SelectedIndex != 0 && _user.Text.Trim().Length == 0) { Warn("Notandanafn vantar."); return; }
            if (_output.Text.Trim().Length == 0) { Warn("Úttaksmöppu vantar."); return; }

            string error;
            var options = AuditOptions.Parse(BuildArguments().ToArray(), out error);
            if (options == null)
            {
                if (string.IsNullOrEmpty(error)) { _log.Text = AuditOptions.Usage(); return; } // --help among the extras
                Warn("Valkostir eru ekki í lagi:" + Environment.NewLine + error);
                return;
            }

            SaveSettings();
            _log.Clear();
            _lastReport = null;
            _openReport.Enabled = false;
            SetStatus("Keyrir...", SystemColors.ControlText);
            _running = true;
            UpdateEnabled();

            var written = new List<string>();
            var worker = new Thread(() =>
            {
                int code;
                try { code = Program.Run(options, written); }
                catch (Exception ex) { Console.Error.WriteLine("FATAL: " + ex); code = 1; }
                try { BeginInvoke((Action)(() => Finished(code, written))); }
                catch (InvalidOperationException) { } // window closed meanwhile
            });
            worker.IsBackground = true;
            worker.Start();
        }

        void Finished(int code, List<string> written)
        {
            _running = false;
            UpdateEnabled();
            _lastReport = written.FirstOrDefault(f => f.EndsWith(".html", StringComparison.OrdinalIgnoreCase));
            _openReport.Enabled = _lastReport != null;
            if (code == 0) SetStatus("Lokið.", Color.DarkGreen);
            else if (code == 2) SetStatus("Lokið, en sumar myndavélar skiluðu ekki mynd.", Color.DarkOrange);
            else SetStatus("Villa - sjá skrána hér að neðan.", Color.Firebrick);
        }

        void SetStatus(string text, Color color)
        {
            _status.Text = text;
            _status.ForeColor = color;
        }

        void Warn(string message)
        {
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void Open(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { Process.Start(path); }
            catch (Exception ex) { Warn("Tókst ekki að opna " + path + Environment.NewLine + ex.Message); }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (_running)
            {
                var answer = MessageBox.Show(this, "Keyrsla er í gangi. Hætta samt?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) { e.Cancel = true; return; }
            }
            SaveSettings();
            // A run in flight holds SDK threads that would keep the process up.
            if (_running) Environment.Exit(1);
        }

        // ---- small parsers ----

        static List<string> SplitList(string text)
        {
            return (text ?? "").Split(';').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }

        /// <summary>Splits on spaces, keeping "quoted parts" whole.</summary>
        static List<string> SplitCommandLine(string text)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            bool quoted = false, any = false;
            foreach (char c in text ?? "")
            {
                if (c == '"') { quoted = !quoted; any = true; }
                else if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (any) result.Add(current.ToString());
                    current.Length = 0;
                    any = false;
                }
                else { current.Append(c); any = true; }
            }
            if (any) result.Add(current.ToString());
            return result;
        }

        // ---- remembered between sessions (never the password) ----

        IEnumerable<KeyValuePair<string, Control>> Remembered()
        {
            yield return new KeyValuePair<string, Control>("server", _server);
            yield return new KeyValuePair<string, Control>("auth", _auth);
            yield return new KeyValuePair<string, Control>("user", _user);
            yield return new KeyValuePair<string, Control>("trustAny", _trustAny);
            yield return new KeyValuePair<string, Control>("customer", _customer);
            yield return new KeyValuePair<string, Control>("output", _output);
            yield return new KeyValuePair<string, Control>("recorders", _recorders);
            yield return new KeyValuePair<string, Control>("locations", _locations);
            yield return new KeyValuePair<string, Control>("switchFiles", _switchFiles);
            yield return new KeyValuePair<string, Control>("pdf", _pdf);
            yield return new KeyValuePair<string, Control>("passwords", _passwords);
            yield return new KeyValuePair<string, Control>("redact", _redact);
            yield return new KeyValuePair<string, Control>("perLocation", _perLocation);
            yield return new KeyValuePair<string, Control>("pagePerRecorder", _pagePerRecorder);
            yield return new KeyValuePair<string, Control>("skipSnapshots", _skipSnapshots);
            yield return new KeyValuePair<string, Control>("health", _health);
            yield return new KeyValuePair<string, Control>("extra", _extra);
        }

        void SaveSettings()
        {
            try
            {
                var lines = new List<string>();
                foreach (var pair in Remembered())
                {
                    string value;
                    if (pair.Value is CheckBox) value = ((CheckBox)pair.Value).Checked ? "1" : "0";
                    else if (pair.Value is ComboBox) value = ((ComboBox)pair.Value).SelectedIndex.ToString();
                    else value = pair.Value.Text;
                    lines.Add(pair.Key + "=" + value);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                File.WriteAllLines(SettingsPath, lines, Encoding.UTF8);
            }
            catch { } // remembering the form is a convenience
        }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                var values = new Dictionary<string, string>();
                foreach (var line in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) values[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
                foreach (var pair in Remembered())
                {
                    string value;
                    if (!values.TryGetValue(pair.Key, out value)) continue;
                    if (pair.Value is CheckBox) ((CheckBox)pair.Value).Checked = value == "1";
                    else if (pair.Value is ComboBox)
                    {
                        int index;
                        var combo = (ComboBox)pair.Value;
                        if (int.TryParse(value, out index) && index >= 0 && index < combo.Items.Count) combo.SelectedIndex = index;
                    }
                    else pair.Value.Text = value;
                }
            }
            catch { }
        }

        /// <summary>Console output of the run, shown in the log box from any thread.</summary>
        sealed class LogWriter : TextWriter
        {
            readonly Form _form;
            readonly TextBox _box;

            public LogWriter(Form form, TextBox box)
            {
                _form = form;
                _box = box;
            }

            public override Encoding Encoding { get { return Encoding.UTF8; } }

            public override void Write(char value) { Append(value.ToString()); }
            public override void Write(string value) { Append(value); }
            public override void Write(char[] buffer, int index, int count) { Append(new string(buffer, index, count)); }

            void Append(string text)
            {
                if (string.IsNullOrEmpty(text)) return;
                try
                {
                    if (_form.IsDisposed || !_form.IsHandleCreated) return;
                    _form.BeginInvoke((Action)(() => { if (!_box.IsDisposed) _box.AppendText(text); }));
                }
                catch (InvalidOperationException) { } // window closing
            }
        }
    }
}
