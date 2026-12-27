using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace WinUiAutomation.Studio
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public static MainWindow s_mainWin = null;
        public static IntPtr s_windowHandle;
        public static bool MatchName { get; set; } = false;
        public static bool MatchClassName { get; set; } = true;
        public static bool MatchAutoId { get; set; } = true;
        internal static bool OmitName => !MatchName;
        internal static bool OmitClassName => !MatchClassName;
        internal static bool OmitAutoId => !MatchAutoId;
        RecordedUiTask selectedTreeViewItem;

        System.Timers.Timer timer = null;
        private bool _isUpdatingSelection = false;
        public static string s_walkDirection = "Up";

        enum UiThreadTask { UpdateTreeView = 3001 };
        public enum UiSelectChangedSource { ComboBoxSelected, TreeViewItemSelected, SelectChangeFinished };

        public MainWindow()
        {
            InitializeComponent();
            checkboxMatchName.IsChecked = MatchName;
            checkboxMatchClassName.IsChecked = MatchClassName;
            checkboxMatchAutoId.IsChecked = MatchAutoId;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            UiAutoLib.Init();

            s_windowHandle = new System.Windows.Interop.WindowInteropHelper(Application.Current.MainWindow).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(s_windowHandle).AddHook(RunOnUiThread);

            s_mainWin = this;
            this.comboBoxRecordedUi.ItemsSource = RecordedUiTask.s_listRecordedUi;
            this.treeUiPath.ItemsSource = UiTreeNode.s_uiTreeNodes;

            KeyboardEventHandler.InitVk2StringMap();
        }

        public static IntPtr RunOnUiThread(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            handled = false;

            if (msg == (int)UiThreadTask.UpdateTreeView)
            {
                if (s_mainWin.SelectChangedSource == UiSelectChangedSource.SelectChangeFinished)
                {
                    bool shouldRefresh = false;
                    lock (RecordedUiTask.s_lockRecordedUi)
                    {
                        if (RecordedUiTask.s_listRecordedUi.Count > 0)
                        {
                            shouldRefresh = true;
                        }
                    }

                    if (shouldRefresh)
                    {
                        // Perform UI refresh operations safely outside of the domain lock scope
                        s_mainWin.comboBoxRecordedUi.ItemsSource = null;
                        s_mainWin.comboBoxRecordedUi.ItemsSource = RecordedUiTask.s_listRecordedUi;
                        s_mainWin.comboBoxRecordedUi.SelectedIndex = RecordedUiTask.s_listRecordedUi.Count - 1;
                        s_mainWin.comboBoxRecordedUi.Items.Refresh();
                        s_mainWin.treeUiPath.Items.Refresh();
                    }
                }
            }

            return IntPtr.Zero;
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            try
            {
                VerifyNodePath.StopVerifyThread();
                MouseEventHandler.UnInit();
                UiAutoLib.UnInit();
                s_mainWin = null;

                if (s_windowHandle != IntPtr.Zero)
                {
                    System.Windows.Interop.HwndSource.FromHwnd(s_windowHandle)?.RemoveHook(RunOnUiThread);
                }

                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cleanup error: {ex.Message}");
            }
            finally
            {
                Environment.Exit(0);
            }
        }

        public bool IsRecording { get; set; }

        public UiSelectChangedSource SelectChangedSource { get; set; }

        private void SetUiInteractionEnabled(bool enabled)
        {
            btnWalkUp.IsEnabled = enabled;
            btnWalkDown.IsEnabled = enabled;
            btnClear.IsEnabled = enabled;
            checkboxMatchName.IsEnabled = enabled;
            checkboxMatchClassName.IsEnabled = enabled;
            checkboxMatchAutoId.IsEnabled = enabled;
            btnSkillJson.IsEnabled = enabled;
            btnDelete.IsEnabled = enabled;
            btnGenerateCode.IsEnabled = enabled;
            btnGenerateWinApp.IsEnabled = enabled;
            treeUiPath.IsEnabled = enabled;
            comboBoxRecordedUi.IsEnabled = enabled;
            rtbNodePath.IsEnabled = enabled;
            textBoxCode.IsEnabled = enabled;
            btnVerify.IsEnabled = enabled;
            btnRecord.IsEnabled = enabled;
        }

        private void btnRecord_Click(object sender, RoutedEventArgs e)
        {
            SelectChangedSource = UiSelectChangedSource.SelectChangeFinished;

            if (btnRecord.IsChecked == true)
            {
                BeginRecordingTiming();
                MouseEventHandler.Init();
                btnRecord.Content = "Stop Recording";
                IsRecording = true;
                SetUiInteractionEnabled(false);
                btnRecord.IsEnabled = true;
            }
            else if (btnRecord.IsChecked == false)
            {
                MainWindow.s_mainWin.IsRecording = false;
                MouseEventHandler.UnInit();
                btnRecord.Content = "Record";
                SetUiInteractionEnabled(true);
            }
        }

        private static DateTime s_lastRecordedTaskTimeUtc = DateTime.MinValue;

        private static void BeginRecordingTiming()
        {
            lock (RecordedUiTask.s_lockRecordedUi)
            {
                s_lastRecordedTaskTimeUtc = DateTime.UtcNow;
            }
        }

        public static void AddRecordedUi(RecordedUiTask uiTask, DateTime? actionStartedTimeUtc = null)
        {
            lock (RecordedUiTask.s_lockRecordedUi)
            {
                DateTime now = DateTime.UtcNow;
                uiTask.RecordedGapMs = s_lastRecordedTaskTimeUtc == DateTime.MinValue
                    ? 0
                    : (int)Math.Min(int.MaxValue, Math.Max(0, ((actionStartedTimeUtc ?? now) - s_lastRecordedTaskTimeUtc).TotalMilliseconds));
                s_lastRecordedTaskTimeUtc = now;

                if (RecordedUiTask.s_listRecordedUi.Count == 0)
                {
                    uiTask.RecordedGapMs = 0;
                }

                RecordedUiTask.s_listRecordedUi.Add(uiTask);

                if (uiTask.UiTaskName != EnumUiTaskName.KeyboardInput)
                {
                    UiTreeNode.AddToUiTree(uiTask);
                }
            }

            NotifyRecordedUiChanged();
        }

        internal static void NotifyRecordedUiChanged() =>
            NativeMethods.PostMessage(s_windowHandle, (int)UiThreadTask.UpdateTreeView, 0, 0);

        private void comboBoxRecordedUi_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingSelection) return;

            var selectedItem = (comboBoxRecordedUi.SelectedItem as RecordedUiTask);
            if (selectedItem == null)
            {
                return;
            }

            try
            {
                _isUpdatingSelection = true;
                SelectChangedSource = UiSelectChangedSource.ComboBoxSelected;

                RefreshSkillJsonPreview();

                if (selectedItem.UiTaskName != EnumUiTaskName.KeyboardInput)
                {
                    rtbNodePath.Text = selectedItem.GetJson(OmitName, OmitClassName, OmitAutoId);
                    SelectTaskInTree(selectedItem);
                }
            }
            finally
            {
                _isUpdatingSelection = false;
                SelectChangedSource = UiSelectChangedSource.SelectChangeFinished;
            }
        }

        private void btnClear_Click(object sender, RoutedEventArgs e)
        {
            lock (RecordedUiTask.s_lockRecordedUi)
            {
                RecordedUiTask.s_listRecordedUi.Clear();
                UiTreeNode.s_uiTreeNodes.Clear();
            }

            this.comboBoxRecordedUi.Items.Refresh();
            treeUiPath.Items.Refresh();

            rtbNodePath.Text = "";
            textBoxCode.Text = "";
        }

        private void ResetToolTip(Object source, System.Timers.ElapsedEventArgs e)
        {
            if (timer != null)
            {
                timer.Stop();
                timer.Elapsed -= ResetToolTip;
                timer = null;
            }

            this.Dispatcher.Invoke(new Action(() =>
            {
                ((ToolTip)btnGenerateCode.ToolTip).IsOpen = false;
                SetButtonToolTipText(btnGenerateCode, "Generate a C# method for recorded UI tasks. Paste into WinUiAutomation.GeneratedApp to run as-is or add custom logic.");
            }), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private static void SetButtonToolTipText(System.Windows.Controls.Button button, string text)
        {
            if (button?.ToolTip is ToolTip toolTip && toolTip.Content is TextBlock textBlock)
            {
                textBlock.Text = text;
            }
        }

        private void btnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (comboBoxRecordedUi.Items == null
                || comboBoxRecordedUi.Items.Count == 0
                || comboBoxRecordedUi.SelectedItem == null)
            {
                return;
            }

            lock (RecordedUiTask.s_lockRecordedUi)
            {
                var selectedIndex = comboBoxRecordedUi.SelectedIndex;
                var uiTask = (RecordedUiTask)comboBoxRecordedUi.SelectedItem;
                if (uiTask == null)
                {
                    return;
                }

                // Remove tree node mapping (applies to non-keyboard tasks)
                if (uiTask.UiTaskName != EnumUiTaskName.KeyboardInput)
                {
                    UiTreeNode.RemoveUiTreeNode(uiTask);
                }

                // Remove task from list
                RecordedUiTask.s_listRecordedUi.Remove(uiTask);

                if (RecordedUiTask.s_listRecordedUi.Count > 0)
                {
                    RecordedUiTask.s_listRecordedUi[0].RecordedGapMs = 0;
                    comboBoxRecordedUi.SelectedIndex = selectedIndex < RecordedUiTask.s_listRecordedUi.Count ? selectedIndex : RecordedUiTask.s_listRecordedUi.Count - 1;
                    comboBoxRecordedUi.SelectedValue = RecordedUiTask.s_listRecordedUi[comboBoxRecordedUi.SelectedIndex];
                }
                else
                {
                    rtbNodePath.Text = "";
                    textBoxCode.Text = "";
                    comboBoxRecordedUi.SelectedItem = null;
                }

                comboBoxRecordedUi.Items.Refresh();
                treeUiPath.Items.Refresh();
            }
        }

        private void HighlightPath()
        {
            var selectedItem = treeUiPath.SelectedItem as UiTreeNode;
            if (selectedItem == null)
            {
                return;
            }

            var path = BuildNodePath(selectedItem);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            RECT rect = new RECT();
            var elementState = new StringBuilder(NativeMethods.BUFFERSIZE);
            UiAutoLib.LocateUiByPath(path, true, ref rect, elementState, elementState.Capacity);
        }

        private RecordedUiTask GetExpandedLeafNode(TreeViewItem tvi, UiTreeNode node, RecordedUiTask recordedUiTask)
        {
            if (tvi == null || node == null)
            {
                return null;
            }

            if (recordedUiTask != null)
            {
                if (node.UiTask == recordedUiTask)
                {
                    return node.UiTask;
                }
            }
            else if (node.Items.Count == 0)
            {
                return node.UiTask;
            }

            foreach (var c in node.Items)
            {
                var subContainer = (TreeViewItem)tvi.ItemContainerGenerator.ContainerFromItem(c);
                if (subContainer != null)
                {
                    if (subContainer.IsExpanded)
                    {
                        var retTemp = GetExpandedLeafNode(subContainer, c, recordedUiTask);
                        if (retTemp != null)
                        {
                            return retTemp;
                        }
                    }
                }
            }

            return null;
        }

        private void SelectTaskInTree(RecordedUiTask task)
        {
            if (task == null)
            {
                return;
            }

            treeUiPath.UpdateLayout();
            foreach (var root in UiTreeNode.s_uiTreeNodes)
            {
                var rootContainer = treeUiPath.ItemContainerGenerator.ContainerFromItem(root) as TreeViewItem;
                var selectedContainer = ExpandSelectedTreeNode(root, rootContainer, task);
                if (selectedContainer != null)
                {
                    selectedContainer.IsSelected = true;
                    selectedContainer.BringIntoView();
                    selectedTreeViewItem = task;
                    return;
                }
            }
        }

        private TreeViewItem UiTreeNode2TreeViewItem(TreeViewItem tvi, UiTreeNode node, UiTreeNode nodeTarget)
        {
            if (tvi == null || node == null)
            {
                return null;
            }

            if (node == nodeTarget)
            {
                return tvi;
            }

            foreach (var c in node.Items)
            {
                var subContainer = (TreeViewItem)tvi.ItemContainerGenerator.ContainerFromItem(c);
                if (subContainer != null)
                {
                    var ret = UiTreeNode2TreeViewItem(subContainer, c, nodeTarget);
                    if (ret != null)
                    {
                        return ret;
                    }
                }
            }

            return null;
        }

        internal static string BuildNodePath(UiTreeNode node)
        {
            if (node == null)
            {
                return null;
            }

            var nodes = new System.Collections.Generic.List<UiTreeNode>();
            while (node != null)
            {
                nodes.Insert(0, node);
                node = node.Parent;
            }

            if (nodes.Count == 0)
            {
                return null;
            }

            return System.Text.Json.JsonSerializer.Serialize(nodes);
        }

        private void treeUiPath_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (_isUpdatingSelection) return;

            var selectedItem = treeUiPath.SelectedItem as UiTreeNode;
            if (selectedItem == null)
            {
                return;
            }

            try
            {
                _isUpdatingSelection = true;
                SelectChangedSource = UiSelectChangedSource.TreeViewItemSelected;

                RecordedUiTask leafUiTask = selectedItem.UiTask;

                if (leafUiTask == null && treeUiPath.Items.Count > 0 && UiTreeNode.s_uiTreeNodes.Count > 0)
                {
                    foreach (var root in UiTreeNode.s_uiTreeNodes)
                    {
                        var rootContainer = treeUiPath.ItemContainerGenerator.ContainerFromItem(root) as TreeViewItem;
                        TreeViewItem tvi = UiTreeNode2TreeViewItem(rootContainer, root, selectedItem);
                        if (tvi != null)
                        {
                            leafUiTask = GetExpandedLeafNode(tvi, selectedItem, selectedTreeViewItem);
                            if (leafUiTask == null)
                            {
                                leafUiTask = GetExpandedLeafNode(tvi, selectedItem, null);
                                selectedTreeViewItem = leafUiTask;
                            }

                            break;
                        }
                    }
                }

                if (leafUiTask == null)
                {
                    return;
                }
                else
                {
                    selectedTreeViewItem = leafUiTask;
                }

                if (leafUiTask != comboBoxRecordedUi.SelectedItem)
                {
                    comboBoxRecordedUi.SelectedItem = leafUiTask;
                }

                if (selectedItem.Items.Count > 0)
                {
                    treeUiPath.ContextMenu = treeUiPath.Resources["UiNode"] as System.Windows.Controls.ContextMenu;
                }
                else
                {
                    treeUiPath.ContextMenu = treeUiPath.Resources["LeafNode"] as System.Windows.Controls.ContextMenu;
                }

                HighlightPath();
            }
            finally
            {
                _isUpdatingSelection = false;
                SelectChangedSource = UiSelectChangedSource.SelectChangeFinished;
            }
        }

        private TreeViewItem ExpandSelectedTreeNode(UiTreeNode uiTreeNode, TreeViewItem tvi, RecordedUiTask recordedUiTask)
        {
            if (tvi == null || uiTreeNode == null)
            {
                return null;
            }

            if (uiTreeNode.Items.Count == 0)
            {
                if (uiTreeNode.UiTask == recordedUiTask)
                {
                    tvi.IsSelected = true;
                    return tvi;
                }
                else
                {
                    return null;
                }
            }

            foreach (var c in uiTreeNode.Items)
            {
                var subContainer = (TreeViewItem)tvi.ItemContainerGenerator.ContainerFromItem(c);
                if (subContainer != null)
                {
                    subContainer.IsExpanded = false;
                }
            }

            foreach (var c in uiTreeNode.Items)
            {
                var subContainer = (TreeViewItem)tvi.ItemContainerGenerator.ContainerFromItem(c);
                if (subContainer != null)
                {
                    var ret = ExpandSelectedTreeNode(c, subContainer, recordedUiTask);
                    if (ret != null)
                    {
                        subContainer.IsExpanded = true;
                        return ret;
                    }
                }
            }

            return null;
        }

        private void Highlight_Click(object sender, RoutedEventArgs e)
        {
            HighlightPath();
        }

        private void MenuRemoveNode_Click(object sender, RoutedEventArgs e)
        {
            var uiTreeNode = treeUiPath.SelectedItem as UiTreeNode;
            if (uiTreeNode == null || uiTreeNode.UiTask == null)
            {
                // Optional: if you want to support removing non-leaf nodes,
                // handle that case here. Otherwise, ensure the menu item is
                // disabled/hidden for non-leaf nodes.
                return;
            }

            var leafUiTask = uiTreeNode.UiTask;

            lock (RecordedUiTask.s_lockRecordedUi)
            {
                var currentJson = leafUiTask.GetJson();
                if (string.IsNullOrWhiteSpace(currentJson))
                    return;

                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(currentJson);
                    if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array ||
                        doc.RootElement.GetArrayLength() <= 1)
                        return;

                    // Build a new path without the last node (the leaf/target)
                    var trimmedNodes = new System.Collections.Generic.List<UiTreeNode>();
                    int index = 0;
                    int lastIndex = doc.RootElement.GetArrayLength() - 1;

                    foreach (var element in doc.RootElement.EnumerateArray())
                    {
                        if (index++ == lastIndex)
                            break;

                        trimmedNodes.Add(ParseUiTreeNode(element));
                    }

                    string newJson = System.Text.Json.JsonSerializer.Serialize(trimmedNodes);

                    // Update the task model and force a rebuild of its internal tree
                    leafUiTask.UpdateJson(newJson);
                    rtbNodePath.Text = leafUiTask.GetJson(OmitName, OmitClassName, OmitAutoId);

                    // Reset every cached task chain before merging. AddToUiTree links
                    // cached chains together, so clearing only the root list can retain
                    // nodes from the previous merged tree.
                    UiTreeNode.s_uiTreeNodes.Clear();
                    foreach (var item in RecordedUiTask.s_listRecordedUi)
                    {
                        if (item.UiTaskName != EnumUiTaskName.KeyboardInput)
                        {
                            item.RebuildUiTreeNode();
                            UiTreeNode.AddToUiTree(item);
                        }
                    }

                    // Refresh UI
                    comboBoxRecordedUi.Items.Refresh();
                    treeUiPath.Items.Refresh();

                    // Refresh code pane if this task is currently selected
                    if (comboBoxRecordedUi.SelectedItem == leafUiTask)
                    {
                        RefreshSkillJsonPreview();
                        SelectTaskInTree(leafUiTask);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to trim JSON node path: {ex.Message}");
                }
            }
        }

        private static UiTreeNode ParseUiTreeNode(System.Text.Json.JsonElement el)
        {
            var node = new UiTreeNode(null);
            if (el.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                return node;
            }

            System.Text.Json.JsonElement value;
            if (el.TryGetProperty("controlType", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                node.Tag = value.GetString();

            if (el.TryGetProperty("position", out value) && value.ValueKind == System.Text.Json.JsonValueKind.Number)
                node.Position = value.GetInt32();

            if (el.TryGetProperty("automationId", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                node.AutomationId = value.GetString();
            if (el.TryGetProperty("className", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                node.ClassName = value.GetString();
            if (el.TryGetProperty("name", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                node.Name = value.GetString();
            if (el.TryGetProperty("fullDescription", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                node.FullDescription = value.GetString();
            if (el.TryGetProperty("expandCollapseState", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                node.ExpandCollapseState = value.GetString();
            if (el.TryGetProperty("itemType", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                node.ItemType = value.GetString();

            if (el.TryGetProperty("x", out value)) node.Left = value.ToString();
            if (el.TryGetProperty("y", out value)) node.Top = value.ToString();
            if (el.TryGetProperty("w", out value)) node.Width = value.ToString();
            if (el.TryGetProperty("h", out value)) node.Height = value.ToString();
            if (el.TryGetProperty("lx", out value)) node.Lx = value.ToString();
            if (el.TryGetProperty("ly", out value)) node.Ly = value.ToString();

            return node;
        }
        private void comboBoxRecordedUi_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(comboBoxRecordedUi.Text))
                comboBoxRecordedUi_ToolTip.Text = comboBoxRecordedUi.Text;
        }

        private void textBoxCode_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(textBoxCode.Text))
                textBoxCode_ToolTip.Text = textBoxCode.Text;
        }

        public static void FinishedPlaying()
        {
            if (s_mainWin == null)
            {
                return;
            }

            s_mainWin.Dispatcher.BeginInvoke(new Action(() =>
            {
                s_mainWin.btnVerify.Content = "Play";
                s_mainWin.SetUiInteractionEnabled(true);
                s_mainWin.btnVerify.IsEnabled = true;

            }), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private async void btnVerify_Click(object sender, RoutedEventArgs e)
        {
            if (this.btnVerify.Content.ToString() == "Stop Playing")
            {
                VerifyNodePath.StopVerifyThread();
            }
            else
            {
                this.btnVerify.Content = "Stop Playing";
                SetUiInteractionEnabled(false);
                btnVerify.IsEnabled = true;
                try
                {
                    await VerifyNodePath.StartVerifyThread();
                }
                catch (Exception exception)
                {
                    FinishedPlaying();
                    MessageBox.Show(this, exception.Message, "Unable to play skill", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void MenuVerify(object sender, RoutedEventArgs e)
        {
            VerifyNodePath.DoVerify(rtbNodePath.Text.Trim());
        }

        private void MenuVerify5Sec(object sender, RoutedEventArgs e)
        {
            System.Threading.Thread.Sleep(5000);
            MenuVerify(null, null);
        }

        public static void ScrollToTask(RecordedUiTask uiTask)
        {
            if (s_mainWin == null)
            {
                return;
            }

            s_mainWin.Dispatcher.BeginInvoke(new Action(() =>
            {
                for (int i = 0; i < s_mainWin.comboBoxRecordedUi.Items.Count; i++)
                {
                    if (s_mainWin.comboBoxRecordedUi.Items[i] == uiTask)
                    {
                        s_mainWin.comboBoxRecordedUi.SelectedIndex = i;
                        break;
                    }
                }

            }), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void btnSkillJson_Click(object sender, RoutedEventArgs e)
        {
            rtbNodePath_MouseDoubleClick(sender, null);
        }

        private void btnGenerateCsCode_Click(object sender, RoutedEventArgs e)
        {
            GenerateCSCode(sender, e);
        }

        private bool ShowRecordingDialog(FileDialog dialog)
        {
            // Share Windows' last-folder history across recording formats and Studio sessions.
            dialog.ClientGuid = new Guid("48a20c32-27e6-4c3e-9bd3-368ae236ccdc");
            dialog.DefaultDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return dialog.ShowDialog(this) == true;
        }

        private void btnGenerateWinApp_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string script = GenerateWinAppScript();

                var dialog = new SaveFileDialog
                {
                    Filter = "PowerShell script (*.ps1)|*.ps1",
                    DefaultExt = "ps1",
                    AddExtension = true,
                    FileName = "recording.winapp.ps1"
                };
                if (!ShowRecordingDialog(dialog))
                    return;

                System.IO.File.WriteAllText(dialog.FileName, script, new UTF8Encoding(false));
                Clipboard.SetText(script);
                MessageBox.Show(this, "WinApp script saved and copied to the clipboard. Review it before running; it sends real desktop input.",
                    "WinApp export", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or FormatException or
                NotSupportedException or System.Text.Json.JsonException or System.IO.IOException or
                UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(this, exception.Message, "Unable to export WinApp commands", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal static string GenerateWinAppScript()
        {
            lock (RecordedUiTask.s_lockRecordedUi)
            {
                return WinAppCodeGenerator.Generate(RecordedUiTask.s_listRecordedUi);
            }
        }

        internal static string IndentCodeBlock(string code, string indent)
        {
            if (string.IsNullOrEmpty(code)) return code;

            var lines = code.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length > 0)
                {
                    lines[i] = indent + lines[i];
                }
            }
            return string.Join(Environment.NewLine, lines);
        }

        private void GenerateCSCode(object sender, RoutedEventArgs e)
        {
            try
            {
                string method;
                lock (RecordedUiTask.s_lockRecordedUi)
                {
                    if (RecordedUiTask.s_listRecordedUi.Count == 0)
                    {
                        MessageBox.Show(this, "Record or load UI tasks before exporting a C# project.",
                            "C# export", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }

                    if (btnRecord.IsChecked == true)
                    {
                        btnRecord_Click(null, null);
                    }

                    method = CSharpProjectExporter.GenerateMethod(RecordedUiTask.s_listRecordedUi,
                        OmitName, OmitClassName, OmitAutoId);
                }

                var dialog = new SaveFileDialog
                {
                    Filter = "C# project (*.csproj)|*.csproj",
                    DefaultExt = "csproj",
                    AddExtension = true,
                    FileName = "WinUiAutomation.GeneratedApp.csproj",
                    OverwritePrompt = false,
                    Title = "Save C# project and Program.cs"
                };
                if (!ShowRecordingDialog(dialog))
                    return;

                if (!CSharpProjectExporter.WriteProject(dialog.FileName, method, files =>
                    MessageBox.Show(this, $"Replace these existing files? Any edits to them will be lost.\n\n{string.Join(Environment.NewLine, files)}",
                        "Confirm C# export", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes))
                    return;

                Clipboard.SetText(method);
                using var project = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = dialog.FileName,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(dialog.FileName),
                    UseShellExecute = true
                });

                this.Dispatcher.Invoke(new Action(() =>
                {
                    SetButtonToolTipText(btnGenerateCode, "C# project saved and opened; generated method copied to clipboard. Review before running.");
                    ((ToolTip)btnGenerateCode.ToolTip).IsOpen = true;

                    timer = new System.Timers.Timer(2000) { Enabled = true, AutoReset = false };
                    timer.Elapsed += ResetToolTip;
                    timer.Start();
                }), System.Windows.Threading.DispatcherPriority.ContextIdle);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or FormatException or
                NotSupportedException or System.Text.Json.JsonException or System.IO.IOException or
                UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, exception.Message, "Unable to export or open C# project", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void rtbNodePath_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var tr = rtbNodePath.Text;
            if (tr.Trim().Length > 0)
            {
                var sfd = new SaveFileDialog()
                {
                    Filter = "Windows UI Skill (*.winui-skill.json)|*.winui-skill.json|JSON files (*.json)|*.json|Legacy Recorded UI (*.uia)|*.uia|All files (*.*)|*.*",
                    DefaultExt = "winui-skill.json",
                    AddExtension = true,
                    FileName = "recording.winui-skill.json"
                };

                if (ShowRecordingDialog(sfd))
                {
                    try
                    {
                        RecordedUiTask.SaveRecordedUiTask(sfd.FileName, OmitName, OmitClassName, OmitAutoId);
                    }
                    catch (Exception exception)
                    {
                        MessageBox.Show(this, exception.Message, "Unable to save skill", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            else
            {
                var ofd = new OpenFileDialog()
                {
                    Filter = "Windows UI Skill (*.winui-skill.json;*.json)|*.winui-skill.json;*.json|Legacy Recorded UI (*.uia)|*.uia|All files (*.*)|*.*",
                    DefaultExt = "winui-skill.json",
                    Multiselect = false
                };

                if (ShowRecordingDialog(ofd))
                {
                    try
                    {
                        RecordedUiTask.ReadRecordedUiTask(ofd.FileName);
                    }
                    catch (Exception exception)
                    {
                        MessageBox.Show(this, exception.Message, "Unable to load skill", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    this.comboBoxRecordedUi.Items.Refresh();
                    this.treeUiPath.Items.Refresh();

                    if (RecordedUiTask.s_listRecordedUi.Count > 0)
                    {
                        this.comboBoxRecordedUi.SelectedIndex = RecordedUiTask.s_listRecordedUi.Count - 1;
                        var last = RecordedUiTask.s_listRecordedUi[this.comboBoxRecordedUi.SelectedIndex];

                        rtbNodePath.Text = last.GetJson(OmitName, OmitClassName, OmitAutoId);
                        RefreshSkillJsonPreview();
                    }
                    else
                    {
                        rtbNodePath.Text = string.Empty;
                        textBoxCode.Text = string.Empty;
                    }
                }
            }
        }

        private void checkboxMatchName_Click(object sender, RoutedEventArgs e)
        {
            MatchName = checkboxMatchName.IsChecked == true;
            RefreshSkillJsonPreview();
        }

        private void checkboxMatchClassName_Click(object sender, RoutedEventArgs e)
        {
            MatchClassName = checkboxMatchClassName.IsChecked == true;
            RefreshSkillJsonPreview();
        }

        private void checkboxMatchAutoId_Click(object sender, RoutedEventArgs e)
        {
            MatchAutoId = checkboxMatchAutoId.IsChecked == true;
            RefreshSkillJsonPreview();
        }

        private void RefreshSkillJsonPreview()
        {
            if (comboBoxRecordedUi.SelectedItem is RecordedUiTask selectedTask &&
                selectedTask.UiTaskName != EnumUiTaskName.KeyboardInput)
            {
                rtbNodePath.Text = selectedTask.GetJson(OmitName, OmitClassName, OmitAutoId);
            }
            textBoxCode.Text = RecordedUiTask.s_listRecordedUi.Count == 0
                ? string.Empty
                : RecordedUiTask.GetSkillJson(removeName: OmitName, removeClassName: OmitClassName, removeAutoId: OmitAutoId);
        }

        private void rbtnUpDown_Click(object sender, RoutedEventArgs e)
        {
            s_walkDirection = btnWalkDown.IsChecked == true ? "Down" : "Up";
        }
    }
}