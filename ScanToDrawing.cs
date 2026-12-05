
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;

namespace ScanToDrawing
{
   
    internal static class Settings
    {        
        public static string TemplatePath = @"C:\CAD\Templates\Reference_Template.dwt";
        public static string OutputFolder = @"C:\CAD\ScanToDrawing\Output";
        public static string AutoCadProgId = "AutoCAD.Application.22";
        public static string AutoCadExePath = @"C:\Program Files\Autodesk\AutoCAD 2018\acad.exe";
        public static readonly bool UsePaperSpace = false;
        public const double ImageAreaLeft = 0.5;
        public const double ImageAreaBottom = 2.5;
        public const double ImageAreaWidth = 16.0;
        public const double ImageAreaHeight = 8.0;
        public const string TagPartNumber = "PART_NUMBER";
        public const string TagDescription = "DESCRIPTION";
        public const string TagRevision = "REV";
        public const string TagDrawnBy = "DRAWN_BY";
        public const string TagDate = "DATE";
        private static readonly string SettingsFile = Path.Combine(AppContext.BaseDirectory, "settings.json");

        private class SavedSettings
        {
            public string TemplatePath { get; set; }
            public string OutputFolder { get; set; }
            public string AutoCadProgId { get; set; }
            public string AutoCadExePath { get; set; }
        }

        public static void Load()
        {
            if (!File.Exists(SettingsFile)) { Save(); return; }   // first run: write defaults to edit later

            var saved = JsonSerializer.Deserialize<SavedSettings>(File.ReadAllText(SettingsFile));
            if (saved == null) return;
            TemplatePath = saved.TemplatePath ?? TemplatePath;
            OutputFolder = saved.OutputFolder ?? OutputFolder;
            AutoCadProgId = saved.AutoCadProgId ?? AutoCadProgId;
            AutoCadExePath = saved.AutoCadExePath ?? AutoCadExePath;
        }

        public static void Save()
        {
            var saved = new SavedSettings
            {
                TemplatePath = TemplatePath, OutputFolder = OutputFolder,
                AutoCadProgId = AutoCadProgId, AutoCadExePath = AutoCadExePath
            };
            File.WriteAllText(SettingsFile,
                JsonSerializer.Serialize(saved, new JsonSerializerOptions { WriteIndented = true }));
        }
    } 

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Settings.Load();
            MessageFilter.Register();   // auto-retry when AutoCAD says "busy"
            Application.Run(new MainForm());
        }
    }

    internal class MainForm : Form
    {
        private readonly TextBox partNumberBox = new TextBox { Width = 300 };
        private readonly TextBox descriptionBox = new TextBox { Width = 300 };
        private readonly TextBox revisionBox = new TextBox { Width = 300, Text = "A" };
        private readonly TextBox drawnByBox = new TextBox { Width = 300, Text = Environment.UserName.ToUpper() };
        private readonly Label statusLabel = new Label { AutoSize = true, MaximumSize = new Size(310, 0) };
        private readonly Label templateLabel = new Label { AutoSize = true, MaximumSize = new Size(310, 0) };
        private readonly Label outputLabel = new Label { AutoSize = true, MaximumSize = new Size(310, 0) };
        private string currentPdfPath;

        public MainForm()
        {
            Text = "Scan to Drawing";
            Width = 360;
            Height = 700;
            TopMost = true; // stays on top of the PDF viewer while you type

            var templateButton = new Button { Text = "Template...", Width = 300, Height = 30 };
            var outputButton = new Button { Text = "Output folder...", Width = 300, Height = 30 };
            var openButton = new Button { Text = "Open scanned PDF...", Width = 300, Height = 35 };
            var createButton = new Button { Text = "Create drawing", Width = 300, Height = 45 };
            templateButton.Click += (s, e) => PickTemplate();
            outputButton.Click += (s, e) => PickOutputFolder();
            openButton.Click += (s, e) => OpenPdf();
            createButton.Click += (s, e) => CreateDrawing();

            var panel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                Padding = new Padding(12), WrapContents = false
            };
            panel.Controls.Add(templateButton);
            panel.Controls.Add(templateLabel);
            panel.Controls.Add(outputButton);
            panel.Controls.Add(outputLabel);
            panel.Controls.Add(new Label { Height = 10 });
            panel.Controls.Add(openButton);
            AddField(panel, "Part number *", partNumberBox);
            AddField(panel, "Description", descriptionBox);
            AddField(panel, "Revision", revisionBox);
            AddField(panel, "Drawn by", drawnByBox);
            panel.Controls.Add(new Label { Height = 10 });
            panel.Controls.Add(createButton);
            panel.Controls.Add(statusLabel);
            Controls.Add(panel);
            ShowPaths();
        }

        private void PickTemplate()
        {
            using (var dialog = new OpenFileDialog { Filter = "AutoCAD template or drawing (*.dwt;*.dwg)|*.dwt;*.dwg" })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                Settings.TemplatePath = dialog.FileName;
                Settings.Save();
                ShowPaths();
            }
        }

        private void PickOutputFolder()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                Settings.OutputFolder = dialog.SelectedPath;
                Settings.Save();
                ShowPaths();
            }
        }

        private void ShowPaths()
        {
            templateLabel.Text = "Template: " + Settings.TemplatePath;
            outputLabel.Text = "Output: " + Settings.OutputFolder;
        }

        private static void AddField(Control panel, string caption, Control box)
        {
            panel.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(3, 12, 3, 0) });
            panel.Controls.Add(box);
        }

        private void OpenPdf()
        {
            using (var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf" })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                currentPdfPath = dialog.FileName;                
                Process.Start(new ProcessStartInfo(currentPdfPath) { UseShellExecute = true });

                partNumberBox.Text = Path.GetFileNameWithoutExtension(currentPdfPath).ToUpper();
                ShowStatus("Loaded: " + Path.GetFileName(currentPdfPath));
            }
        }

        private void CreateDrawing()
        {
            if (currentPdfPath == null) { ShowStatus("Open a PDF first."); return; }
            if (string.IsNullOrWhiteSpace(partNumberBox.Text)) { ShowStatus("Part number is required."); return; }

            try
            {
                Cursor = Cursors.WaitCursor;
                Directory.CreateDirectory(Settings.OutputFolder);

                string baseName = MakeSafeFileName(partNumberBox.Text.Trim() + "_REV" + revisionBox.Text.Trim());
                string drawingPath = Path.Combine(Settings.OutputFolder, baseName + ".dwg");
                string scanCopyPath = Path.Combine(Settings.OutputFolder, baseName + ".pdf");

                if (File.Exists(drawingPath) &&
                    MessageBox.Show(baseName + ".dwg already exists. Replace it?", "File exists",
                                    MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;

                File.Copy(currentPdfPath, scanCopyPath, overwrite: true);

                ShowStatus("Building drawing in AutoCAD...");
                var titleBlockValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [Settings.TagPartNumber] = partNumberBox.Text.Trim().ToUpper(),
                    [Settings.TagDescription] = descriptionBox.Text.Trim().ToUpper(),
                    [Settings.TagRevision] = revisionBox.Text.Trim().ToUpper(),
                    [Settings.TagDrawnBy] = drawnByBox.Text.Trim().ToUpper(),
                    [Settings.TagDate] = DateTime.Today.ToString("MM/dd/yyyy")
                };
                AutoCadDrawingBuilder.Build(scanCopyPath, drawingPath, titleBlockValues);

                ShowStatus("Done: " + drawingPath + "\n\nIt's open in AutoCAD for a quick check.\n" +
                           "Check in both the .dwg and the .pdf.");
            }
            catch (Exception ex)
            {
                ShowStatus("Failed: " + ex.Message);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void ShowStatus(string message)
        {
            statusLabel.Text = message;
            statusLabel.Refresh();
        }

        private static string MakeSafeFileName(string name) =>
            Path.GetInvalidFileNameChars().Aggregate(name, (current, bad) => current.Replace(bad, '-'));
    }

    internal static class AutoCadDrawingBuilder
    {
        public static void Build(string pdfPath, string drawingPath, Dictionary<string, string> titleBlockValues)
        {
            dynamic acad = ComHelper.GetOrStart(Settings.AutoCadProgId);
            WaitUntilAutoCadReady(acad);   // a freshly started AutoCAD ignores commands while it loads

            dynamic drawing = Retry(() => acad.Documents.Add(Settings.TemplatePath));
            Retry(() => { drawing.Activate(); return null; });
            WaitUntilAutoCadReady(acad);
            
            Retry(() => { drawing.ActiveSpace = Settings.UsePaperSpace ? 0 : 1; return null; });
            if (Settings.UsePaperSpace)
                Retry(() => { drawing.MSpace = false; return null; });  // make sure we're not inside a viewport

            int paperBefore = (int)drawing.PaperSpace.Count;
            int modelBefore = (int)drawing.ModelSpace.Count;
            
            string point = Settings.ImageAreaLeft + "," + Settings.ImageAreaBottom;
            string command = "-PDFPATCH\n" + pdfPath + "\n1\n" + point + "\n1\no\n";
            Retry(() => { drawing.SendCommand(command); return null; });
            WaitUntilIdle(drawing);

            dynamic space;
            if ((int)drawing.PaperSpace.Count > paperBefore) space = drawing.PaperSpace;
            else if ((int)drawing.ModelSpace.Count > modelBefore) space = drawing.ModelSpace;
            else throw new InvalidOperationException(
                "The PDF didn't attach. In AutoCAD press F2 to see the command history and what -PDFATTACH asked.");

            dynamic underlay = space.Item((int)space.Count - 1);
            FitIntoImageArea(underlay);
            FillTitleBlock(drawing.PaperSpace, titleBlockValues);   // title block could be in either space
            FillTitleBlock(drawing.ModelSpace, titleBlockValues);

            Retry(() => { drawing.Regen(1); return null; });            // 1 = all viewports
            Retry(() => { drawing.SaveAs(drawingPath); return null; });
        }

        private static void FitIntoImageArea(dynamic entity)
        {
            object minObj, maxObj;
            entity.GetBoundingBox(out minObj, out maxObj);
            var min = (double[])minObj;
            var max = (double[])maxObj;

            double width = max[0] - min[0];
            double height = max[1] - min[1];
            double scale = Math.Min(Settings.ImageAreaWidth / width, Settings.ImageAreaHeight / height);

            entity.ScaleEntity(new[] { min[0], min[1], 0.0 }, scale);
            entity.Move(new[] { min[0], min[1], 0.0 },
                        new[] { Settings.ImageAreaLeft, Settings.ImageAreaBottom, 0.0 });
        }

        private static void FillTitleBlock(dynamic space, Dictionary<string, string> values)
        {
            foreach (dynamic entity in space)
            {
                if ((string)entity.ObjectName != "AcDbBlockReference" || !(bool)entity.HasAttributes)
                    continue;

                foreach (dynamic attribute in (object[])entity.GetAttributes())
                {
                    if (values.TryGetValue((string)attribute.TagString, out string value))
                        attribute.TextString = value;
                }
            }
        }

        private static void WaitUntilAutoCadReady(dynamic acad)
        {
            for (int i = 0; i < 120; i++)
            {
                try
                {
                    if ((bool)acad.GetAcadState().IsQuiescent) return;
                }
                catch (Exception) { /* still starting or busy, keep waiting */ }
                Thread.Sleep(500);
            }
            throw new TimeoutException("AutoCAD didn't become ready within 60 seconds.");
        }

        private static void WaitUntilIdle(dynamic drawing)
        {
            for (int i = 0; i < 60; i++)
            {
                Thread.Sleep(500);
                try
                {
                    if (Convert.ToInt32(drawing.GetVariable("CMDACTIVE")) == 0) return;
                }
                catch (Exception) { /* AutoCAD busy, keep waiting */ }
            }
            throw new TimeoutException("AutoCAD took too long to attach the PDF.");
        }

        private static dynamic Retry(Func<dynamic> action, int attempts = 10)
        {
            for (int i = 1; ; i++)
            {
                try { return action(); }
                catch (Exception ex) when (IsAutoCadBusy(ex) && i < attempts)
                {
                    Thread.Sleep(500);
                }
            }
        }

        private static bool IsAutoCadBusy(Exception ex) =>
            ex.HResult == unchecked((int)0x80010001) || ex.HResult == unchecked((int)0x8001010A) ||
            ex.Message.Contains("0x80010001") || ex.Message.Contains("0x8001010A");
    }

    [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOleMessageFilter
    {
        [PreserveSig] int HandleInComingCall(int callType, IntPtr taskCaller, int tickCount, IntPtr interfaceInfo);
        [PreserveSig] int RetryRejectedCall(IntPtr taskCallee, int tickCount, int rejectType);
        [PreserveSig] int MessagePending(IntPtr taskCallee, int tickCount, int pendingType);
    }

    internal class MessageFilter : IOleMessageFilter
    {
        [DllImport("ole32.dll")]
        private static extern int CoRegisterMessageFilter(IOleMessageFilter newFilter, out IOleMessageFilter oldFilter);

        public static void Register() => CoRegisterMessageFilter(new MessageFilter(), out _);

        public int HandleInComingCall(int callType, IntPtr taskCaller, int tickCount, IntPtr interfaceInfo) => 0;

        public int RetryRejectedCall(IntPtr taskCallee, int tickCount, int rejectType)
        {
            const int SERVERCALL_RETRYLATER = 2;
            if (rejectType == SERVERCALL_RETRYLATER && tickCount < 60000) return 250; // retry in 250 ms, up to 60 s
            return -1;                                                                 // give up
        }

        public int MessagePending(IntPtr taskCallee, int tickCount, int pendingType) => 2; // PENDINGMSG_WAITDEFPROCESS
    }

    internal static class ComHelper
    {
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        private static extern int CLSIDFromProgID(string progId, out Guid clsid);

        [DllImport("oleaut32.dll", PreserveSig = false)]
        private static extern void GetActiveObject(ref Guid clsid, IntPtr reserved,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);

        public static dynamic GetOrStart(string progId)
        {
            if (CLSIDFromProgID(progId, out Guid clsid) != 0)
                throw new InvalidOperationException(progId + " is not installed on this PC.");

            object running = TryGetRunning(clsid);   // AutoCAD already open?
            if (running != null) return running;

            Process.Start(new ProcessStartInfo(Settings.AutoCadExePath) { UseShellExecute = true });
            for (int i = 0; i < 240; i++)                // up to 2 minutes
            {
                Thread.Sleep(500);
                running = TryGetRunning(clsid);
                if (running != null) return running;
            }
            throw new TimeoutException("AutoCAD started but didn't connect within 2 minutes.");
        }

        private static object TryGetRunning(Guid clsid)
        {
            try
            {
                GetActiveObject(ref clsid, IntPtr.Zero, out object running);
                return running;
            }
            catch (COMException)
            {
                return null;
            }
        }
    }
}
