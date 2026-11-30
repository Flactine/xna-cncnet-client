using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using ClientCore;
using ClientCore.Extensions;

using ClientGUI;

using DTAClient.Domain;
using DTAClient.DXGUI.Campaign;
using DTAClient.DXGUI.Generic.LoadGamePanels;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

using Image = SixLabors.ImageSharp.Image;

namespace DTAClient.DXGUI.Generic
{
    /// <summary>
    /// A window for loading saved singleplayer games and replays.
    /// </summary>
    public class GameLoadingWindow : XNAWindow
    {
        private const string SAVED_GAMES_DIRECTORY = "Saved Games";
        private const string SAVE_GAME_THUMBS_DIRECTORY = "Thumbs";

        private const int DEFAULT_WINDOW_WIDTH = 820;
        private const int DEFAULT_WINDOW_HEIGHT = 520;
        private const int REPLAY_WINDOW_WIDTH = 700;
        private const int REPLAY_WINDOW_HEIGHT = 575;
        private const int SAVE_GAME_THUMBNAIL_WINDOW_WIDTH = 820;
        private const int SAVE_GAME_THUMBNAIL_WIDTH = 320;
        private const int SAVE_GAME_THUMBNAIL_HEIGHT = 176;
        private const int BUTTON_WIDTH = 110;
        private const int BUTTON_HEIGHT = 23;
        private const int BUTTON_SPACING = 10;
        private const int MARGIN = 12;
        private const int SAVED_GAMES_TAB_INDEX = 0;
        private const int REPLAYS_TAB_INDEX = 1;
        private const int DATE_COLUMN_WIDTH = 214;

        public GameLoadingWindow(WindowManager windowManager, DiscordHandler discordHandler, CampaignTagSelector campaignTagSelector) : base(windowManager)
        {
            this.discordHandler = discordHandler;
            this.campaignTagSelector = campaignTagSelector;
        }

        private DiscordHandler discordHandler;
        private CampaignTagSelector campaignTagSelector;

        private XNAMultiColumnListBox lbSaveGameList;
        private XNAClientButton btnLaunch;
        private XNAClientButton btnDelete;
        private XNAClientButton btnCancel;

        private XNAClientTabControl tabControl;
        private ReplaysPanel replaysPanel;
        private SaveGameThumbnailPanel pnlSaveGamePreview;

        private List<SavedGame> savedGames = new List<SavedGame>();
        private bool initialized;
        private bool showSaveGameThumbnails;

        private string currentThumbnailFileName;
        private Texture2D currentThumbnail;

        private bool IsReplayTabSelected => tabControl != null && tabControl.SelectedTabIndex == REPLAYS_TAB_INDEX;

        public override void Initialize()
        {
            Name = "GameLoadingWindow";
            BackgroundTexture = AssetLoader.LoadTexture("loadmissionbg.png");

            bool replaySupport = ReplayManager.IsSupported;

            ClientRectangle = replaySupport
                ? new Rectangle(0, 0, REPLAY_WINDOW_WIDTH, REPLAY_WINDOW_HEIGHT)
                : new Rectangle(0, 0, DEFAULT_WINDOW_WIDTH, DEFAULT_WINDOW_HEIGHT);
            CenterOnParent();

            if (replaySupport)
                CreateReplayControls();

            Rectangle contentRectangle = GetContentRectangle();

            lbSaveGameList = new XNAMultiColumnListBox(WindowManager);
            lbSaveGameList.Name = nameof(lbSaveGameList);
            lbSaveGameList.ClientRectangle = contentRectangle;
            lbSaveGameList.AddColumn("SAVED GAME NAME".L10N("Client:Main:SavedGameNameColumnHeader"), contentRectangle.Width - DATE_COLUMN_WIDTH);
            lbSaveGameList.AddColumn("DATE / TIME".L10N("Client:Main:SavedGameDateTimeColumnHeader"), DATE_COLUMN_WIDTH);
            lbSaveGameList.BackgroundTexture = AssetLoader.CreateTexture(new Color(0, 0, 0, 128), 1, 1);
            lbSaveGameList.PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
            lbSaveGameList.SelectedIndexChanged += ListBox_SelectedIndexChanged;
            lbSaveGameList.AllowKeyboardInput = true;

            int buttonY = Height - BUTTON_HEIGHT - MARGIN;
            int launchX = (Width - ((BUTTON_WIDTH * 3) + (BUTTON_SPACING * 2))) / 2;

            btnLaunch = new XNAClientButton(WindowManager);
            btnLaunch.Name = nameof(btnLaunch);
            btnLaunch.ClientRectangle = new Rectangle(launchX, buttonY, BUTTON_WIDTH, BUTTON_HEIGHT);
            btnLaunch.Text = "Load".L10N("Client:Main:ButtonLoad");
            btnLaunch.AllowClick = false;
            btnLaunch.LeftClick += BtnLaunch_LeftClick;

            btnDelete = new XNAClientButton(WindowManager);
            btnDelete.Name = nameof(btnDelete);
            btnDelete.ClientRectangle = new Rectangle(btnLaunch.Right + 10, btnLaunch.Y, 110, 23);
            btnDelete.Text = "Delete".L10N("Client:Main:ButtonDelete");
            btnDelete.AllowClick = false;
            btnDelete.LeftClick += BtnDelete_LeftClick;

            btnCancel = new XNAClientButton(WindowManager);
            btnCancel.Name = nameof(btnCancel);
            btnCancel.ClientRectangle = new Rectangle(btnDelete.Right + 10, btnLaunch.Y, 110, 23);
            btnCancel.Text = "Cancel".L10N("Client:Main:ButtonCancel");
            btnCancel.LeftClick += BtnCancel_LeftClick;

            if (tabControl != null)
                AddChild(tabControl);

            AddChild(lbSaveGameList);

            if (replaysPanel != null)
            {
                AddChild(replaysPanel);
                replaysPanel.Disable();
            }

            AddChild(btnLaunch);
            AddChild(btnDelete);
            AddChild(btnCancel);

            base.Initialize();

            initialized = true;

            ListSaves();
            UpdateButtonStates();
        }

        public override void Kill()
        {
            if (pnlSaveGamePreview != null)
                SetThumbnail(null, null);

            base.Kill();
        }

        private void CreateReplayControls()
        {
            tabControl = new XNAClientTabControl(WindowManager);
            tabControl.Name = nameof(tabControl);
            tabControl.ClientRectangle = new Rectangle(MARGIN, MARGIN, 0, BUTTON_HEIGHT);
            tabControl.FontIndex = 1;
            tabControl.ClickSound = new EnhancedSoundEffect("button.wav");
            tabControl.AddTab("Saved Games".L10N("Client:Main:TabSavedGames"), UIDesignConstants.BUTTON_WIDTH_133);
            tabControl.AddTab("Replays".L10N("Client:Main:TabReplays"), UIDesignConstants.BUTTON_WIDTH_133);
            tabControl.SelectedTabIndex = SAVED_GAMES_TAB_INDEX;
            tabControl.SelectedIndexChanged += TabControl_SelectedIndexChanged;

            replaysPanel = new ReplaysPanel(WindowManager, discordHandler, campaignTagSelector);
            replaysPanel.ClientRectangle = GetReplayContentRectangle();
            replaysPanel.SelectionChanged += (_, _) => UpdateButtonStates();
            replaysPanel.LaunchRequested += (_, _) => Disable();
        }

        private Rectangle GetReplayContentRectangle()
        {
            int contentTop = tabControl.Bottom + MARGIN;
            int contentHeight = Height - BUTTON_HEIGHT - (MARGIN * 2) - contentTop;

            return new Rectangle(MARGIN, contentTop, Width - (MARGIN * 2), contentHeight);
        }

        private Rectangle GetContentRectangle()
        {
            return tabControl != null
                ? GetReplayContentRectangle()
                : new Rectangle(13, 13, Width - 26, 457);
        }

        protected override void OnEnabledChanged(object sender, EventArgs args)
        {
            base.OnEnabledChanged(sender, args);

            if (Enabled && initialized)
                RefreshSelectedTab();
        }

        private void TabControl_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (IsReplayTabSelected)
            {
                lbSaveGameList.Disable();
                replaysPanel.Enable();

                if (pnlSaveGamePreview != null)
                    pnlSaveGamePreview.Disable();
            }
            else
            {
                replaysPanel.Disable();
                lbSaveGameList.Enable();

                if (pnlSaveGamePreview != null && showSaveGameThumbnails)
                    pnlSaveGamePreview.Enable();
            }

            RefreshSelectedTab();
        }

        private void RefreshSelectedTab()
        {
            if (IsReplayTabSelected)
                replaysPanel.Refresh();
            else
                ListSaves();

            UpdateButtonStates();
        }

        private void UpdateButtonStates()
        {
            if (!initialized)
                return;

            if (IsReplayTabSelected)
            {
                btnLaunch.Text = replaysPanel.LaunchButtonText;
                btnLaunch.AllowClick = replaysPanel.CanLaunch;
                btnDelete.AllowClick = replaysPanel.CanDelete;
                return;
            }

            btnLaunch.Text = "Load".L10N("Client:Main:ButtonLoad");
            btnLaunch.AllowClick = lbSaveGameList.SelectedIndex > -1;
            btnDelete.AllowClick = lbSaveGameList.SelectedIndex > -1;
        }

        private void ListBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateButtonStates();
            UpdateSaveGamePreview();
        }

        private void UpdateSaveGameThumbnailLayout()
        {
            bool show = HasSaveGameThumbnails();

            if (show == showSaveGameThumbnails && (!show || pnlSaveGamePreview != null))
                return;

            showSaveGameThumbnails = show;

            // The preview needs room next to the save list, so widen the window when thumbnails exist.
            int windowWidth;

            if (show)
                windowWidth = SAVE_GAME_THUMBNAIL_WINDOW_WIDTH;
            else
                windowWidth = tabControl != null ? REPLAY_WINDOW_WIDTH : DEFAULT_WINDOW_WIDTH;

            if (Width != windowWidth)
            {
                ClientRectangle = new Rectangle(0, 0, windowWidth, Height);
                CenterOnParent();
            }

            Rectangle contentRectangle = GetContentRectangle();
            Rectangle listRectangle = contentRectangle;

            if (show)
            {
                if (pnlSaveGamePreview == null)
                {
                    pnlSaveGamePreview = new SaveGameThumbnailPanel(WindowManager);
                    pnlSaveGamePreview.Name = nameof(pnlSaveGamePreview);
                    AddChild(pnlSaveGamePreview);
                }

                pnlSaveGamePreview.ClientRectangle = new Rectangle(
                    contentRectangle.Right - SAVE_GAME_THUMBNAIL_WIDTH, contentRectangle.Y,
                    SAVE_GAME_THUMBNAIL_WIDTH, SAVE_GAME_THUMBNAIL_HEIGHT);

                listRectangle = new Rectangle(contentRectangle.X, contentRectangle.Y,
                    contentRectangle.Width - SAVE_GAME_THUMBNAIL_WIDTH - MARGIN, contentRectangle.Height);

                if (IsReplayTabSelected)
                    pnlSaveGamePreview.Disable();
                else
                    pnlSaveGamePreview.Enable();
            }
            else if (pnlSaveGamePreview != null)
            {
                pnlSaveGamePreview.Disable();
                SetThumbnail(null, null);
            }

            ResizeSaveGameList(listRectangle);

            int buttonY = Height - BUTTON_HEIGHT - MARGIN;
            int launchX = (Width - ((BUTTON_WIDTH * 3) + (BUTTON_SPACING * 2))) / 2;

            btnLaunch.ClientRectangle = new Rectangle(launchX, buttonY, BUTTON_WIDTH, BUTTON_HEIGHT);
            btnDelete.ClientRectangle = new Rectangle(btnLaunch.Right + 10, buttonY, BUTTON_WIDTH, BUTTON_HEIGHT);
            btnCancel.ClientRectangle = new Rectangle(btnDelete.Right + 10, buttonY, BUTTON_WIDTH, BUTTON_HEIGHT);
        }

        private void ResizeSaveGameList(Rectangle rectangle)
        {
            // Resize the name column before resizing the list, because the list box adjusts
            // the width of its last column to fill the remaining space.
            lbSaveGameList.ChangeColumnWidth(0, rectangle.Width - DATE_COLUMN_WIDTH);
            lbSaveGameList.ClientRectangle = rectangle;
        }

        public void Open()
        {
            Enable();
        }

        /// <summary>
        /// Opens the window on the Replays tab with the given replay selected.
        /// </summary>
        /// <param name="fileName">The replay's file name in the replay directory.</param>
        public void OpenReplay(string fileName)
        {
            if (replaysPanel == null)
                return;

            replaysPanel.SelectOnNextRefresh(fileName);

            // Switching tabs refreshes the list, which selects the replay.
            if (!IsReplayTabSelected)
                tabControl.SelectedTabIndex = REPLAYS_TAB_INDEX;
            else if (Enabled)
                RefreshSelectedTab();

            Enable();
        }

        private void BtnCancel_LeftClick(object sender, EventArgs e)
        {
            Disable();
        }

        private void BtnLaunch_LeftClick(object sender, EventArgs e)
        {
            if (IsReplayTabSelected)
            {
                replaysPanel.Launch();
                return;
            }

            SavedGame sg = savedGames[lbSaveGameList.SelectedIndex];
            Logger.Log("Loading saved game " + sg.FileName);

            Mission mission = campaignTagSelector.UniqueIDToMissions.GetValueOrDefault(sg.CustomMissionID, null);

            CustomMissionHelper.DeleteSupplementalMissionFiles();

            if (mission != null)
                CustomMissionHelper.CopySupplementalMissionFiles(mission);

            FileInfo spawnerSettingsFile = SafePath.GetFile(ProgramConstants.GamePath, ProgramConstants.SPAWNER_SETTINGS);

            if (spawnerSettingsFile.Exists)
                spawnerSettingsFile.Delete();

            IniFile spawnIni = new()
            {
                Comment = "Generated by CnCNet Client"
            };

            IniSection spawnIniSettings = new("Settings");
            spawnIniSettings.AddKey("Scenario", "spawnmap.ini");
            spawnIniSettings.AddKey("SaveGameName", sg.FileName);
            spawnIniSettings.AddKey("LoadSaveGame", "Yes");
            spawnIniSettings.AddKey("SidebarHack", ClientConfiguration.Instance.SidebarHack.ToString());
            spawnIniSettings.AddKey("CustomLoadScreen", LoadingScreenController.GetLoadScreenName("g"));
            spawnIniSettings.AddKey("Firestorm", "No");
            spawnIniSettings.AddKey("GameSpeed", UserINISettings.Instance.GameSpeed.ToString());

            spawnIni.AddSection(spawnIniSettings);

            if (mission != null)
            {
                spawnIniSettings.AddKey("CustomMissionID", sg.CustomMissionID.ToString());
                CampaignSelector.WriteMissionSectionToSpawnIni(spawnIni, mission);
            }

            // Apply forced options from GameOptions.ini
            IniFile gameOptionsIni = new IniFile(SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(),
                ClientConfiguration.GAME_OPTIONS));
            CampaignSelector.ApplyCampaignForcedSpawnIniOptions(spawnIni, gameOptionsIni);

            spawnIni.WriteIniFile(spawnerSettingsFile.FullName);

            FileInfo spawnMapIniFile = SafePath.GetFile(ProgramConstants.GamePath, "spawnmap.ini");

            if (spawnMapIniFile.Exists)
                spawnMapIniFile.Delete();

            using (var spawnMapStreamWriter = new StreamWriter(spawnMapIniFile.FullName))
            {
                spawnMapStreamWriter.WriteLine("[Map]");
                spawnMapStreamWriter.WriteLine("Size=0,0,50,50");
                spawnMapStreamWriter.WriteLine("LocalSize=0,0,50,50");
                spawnMapStreamWriter.WriteLine();
            }

            discordHandler.UpdatePresence(sg.GUIName, true);

            Disable();
            GameProcessLogic.GameProcessExited += GameProcessExited_Callback;

            GameProcessLogic.StartGameProcess(WindowManager);
        }

        private void BtnDelete_LeftClick(object sender, EventArgs e)
        {
            if (IsReplayTabSelected)
            {
                replaysPanel.Delete();
                return;
            }

            SavedGame sg = savedGames[lbSaveGameList.SelectedIndex];
            var msgBox = new XNAMessageBox(WindowManager, "Delete Confirmation".L10N("Client:Main:DeleteConfirmationTitle"),
                string.Format(("The following saved game will be deleted permanently:\n\n" +
                    "Filename: {0}\n" +
                    "Saved game name: {1}\n" +
                    "Date and time: {2}\n\n" +
                    "Are you sure you want to proceed?").L10N("Client:Main:DeleteConfirmationText"),
                    sg.FileName, Renderer.GetSafeString(sg.GUIName, lbSaveGameList.FontIndex), sg.LastModified.ToString()),
                XNAMessageBoxButtons.YesNo);
            msgBox.Show();
            msgBox.YesClickedAction = DeleteMsgBox_YesClicked;
        }

        private void DeleteMsgBox_YesClicked(XNAMessageBox obj)
        {
            SavedGame sg = savedGames[lbSaveGameList.SelectedIndex];

            Logger.Log("Deleting saved game " + sg.FileName);
            SafePath.DeleteFileIfExists(ProgramConstants.GamePath, SAVED_GAMES_DIRECTORY, sg.FileName);
            ListSaves();
        }

        private void GameProcessExited_Callback()
        {
            WindowManager.AddCallback(new Action(GameProcessExited), null);
        }

        protected virtual void GameProcessExited()
        {
            GameProcessLogic.GameProcessExited -= GameProcessExited_Callback;

            CustomMissionHelper.DeleteSupplementalMissionFiles();

            discordHandler.UpdatePresence();
        }

        public void ListSaves()
        {
            UpdateSaveGameThumbnailLayout();

            savedGames.Clear();
            lbSaveGameList.ClearItems();
            lbSaveGameList.SelectedIndex = -1;

            DirectoryInfo savedGamesDirectoryInfo = SafePath.GetDirectory(ProgramConstants.GamePath, SAVED_GAMES_DIRECTORY);

            if (!savedGamesDirectoryInfo.Exists)
            {
                Logger.Log("Saved Games directory not found!");
                UpdateSaveGamePreview();
                return;
            }

            IEnumerable<FileInfo> files = savedGamesDirectoryInfo.EnumerateFiles("*.SAV", SearchOption.TopDirectoryOnly);

            foreach (FileInfo file in files)
            {
                // Note: ParseSaveGame modifies savedGames
                ParseSaveGame(file.FullName);
            }

            savedGames = savedGames.OrderBy(sg => sg.LastModified.Ticks).ToList();
            savedGames.Reverse();

            foreach (SavedGame sg in savedGames)
            {
                string[] item = new string[] {
                    Renderer.GetSafeString(sg.GUIName, lbSaveGameList.FontIndex),
                    sg.LastModified.ToString() };
                lbSaveGameList.AddItem(item, true);
            }

            UpdateSaveGamePreview();
        }

        private void ParseSaveGame(string fileName)
        {
            string shortName = Path.GetFileName(fileName);

            SavedGame sg = new SavedGame(shortName);
            if (sg.ParseInfo())
                savedGames.Add(sg);
        }

        private void UpdateSaveGamePreview()
        {
            if (pnlSaveGamePreview == null || !showSaveGameThumbnails)
                return;

            SavedGame selectedSaveGame = null;

            if (lbSaveGameList.SelectedIndex > -1 && lbSaveGameList.SelectedIndex < savedGames.Count)
                selectedSaveGame = savedGames[lbSaveGameList.SelectedIndex];

            if (selectedSaveGame == null)
            {
                SetThumbnail(null, null);
                return;
            }

            if (selectedSaveGame.FileName == currentThumbnailFileName)
                return;

            SetThumbnail(selectedSaveGame.FileName, LoadThumbnail(selectedSaveGame.FileName));
        }

        private void SetThumbnail(string fileName, Texture2D thumbnail)
        {
            currentThumbnailFileName = fileName;

            if (currentThumbnail != thumbnail)
            {
                currentThumbnail?.Dispose();
                currentThumbnail = thumbnail;
            }

            pnlSaveGamePreview.SetThumbnail(currentThumbnail);
            pnlSaveGamePreview.PlaceholderText = fileName == null
                ? null
                : "No preview available.".L10N("Client:Main:SavedGamePreviewUnavailable");
        }

        private Texture2D LoadThumbnail(string saveGameFileName)
        {
            FileInfo thumbnailFile = GetThumbnailFile(saveGameFileName);

            if (thumbnailFile == null)
                return null;

            try
            {
                using (Image image = Image.Load(thumbnailFile.FullName))
                {
                    return AssetLoader.TextureFromImage(image);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Failed to load saved game thumbnail " + thumbnailFile.FullName + ": " + ex.Message);
                return null;
            }
        }

        private static FileInfo GetThumbnailFile(string saveGameFileName)
        {
            string thumbnailBaseName = Path.GetFileNameWithoutExtension(saveGameFileName);

            FileInfo thumbnailFile = SafePath.GetFile(ProgramConstants.GamePath,
                SAVED_GAMES_DIRECTORY, SAVE_GAME_THUMBS_DIRECTORY, thumbnailBaseName + ".bmp");

            if (thumbnailFile.Exists)
                return thumbnailFile;

            thumbnailFile = SafePath.GetFile(ProgramConstants.GamePath,
                SAVED_GAMES_DIRECTORY, SAVE_GAME_THUMBS_DIRECTORY, thumbnailBaseName + ".BMP");

            return thumbnailFile.Exists ? thumbnailFile : null;
        }

        /// <summary>
        /// Returns whether at least one saved game has a thumbnail. This way the preview pane
        /// is only reserved for mods that actually provide save game thumbnails.
        /// </summary>
        private static bool HasSaveGameThumbnails()
        {
            DirectoryInfo savedGamesDirectory = SafePath.GetDirectory(ProgramConstants.GamePath,
                SAVED_GAMES_DIRECTORY);
            DirectoryInfo thumbnailsDirectory = SafePath.GetDirectory(ProgramConstants.GamePath,
                SAVED_GAMES_DIRECTORY, SAVE_GAME_THUMBS_DIRECTORY);

            if (!savedGamesDirectory.Exists || !thumbnailsDirectory.Exists)
                return false;

            var thumbnailFileNames = new HashSet<string>(
                thumbnailsDirectory.EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                    .Where(file => string.Equals(file.Extension, ".bmp", StringComparison.OrdinalIgnoreCase))
                    .Select(file => Path.GetFileNameWithoutExtension(file.Name)),
                StringComparer.OrdinalIgnoreCase);

            if (thumbnailFileNames.Count == 0)
                return false;

            return savedGamesDirectory.EnumerateFiles("*.SAV", SearchOption.TopDirectoryOnly)
                .Any(file => thumbnailFileNames.Contains(Path.GetFileNameWithoutExtension(file.Name)));
        }

        /// <summary>
        /// A panel that displays a save game thumbnail scaled to fit its area while preserving
        /// the thumbnail's aspect ratio.
        /// </summary>
        private sealed class SaveGameThumbnailPanel : XNAPanel
        {
            private const int PLACEHOLDER_FONT_INDEX = 0;

            private Texture2D thumbnail;

            public SaveGameThumbnailPanel(WindowManager windowManager) : base(windowManager)
            {
                InputEnabled = false;
                BackgroundTexture = AssetLoader.CreateTexture(new Color(0, 0, 0, 128), 1, 1);
                PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.STRETCHED;
            }

            public string PlaceholderText { get; set; }

            /// <summary>
            /// Sets the thumbnail to display. The panel does not take ownership of the texture.
            /// </summary>
            public void SetThumbnail(Texture2D texture) => thumbnail = texture;

            public override void Draw(GameTime gameTime)
            {
                DrawPanel();

                if (thumbnail != null)
                {
                    float scale = Math.Min((float)Width / thumbnail.Width, (float)Height / thumbnail.Height);
                    int drawWidth = Math.Max(1, (int)(thumbnail.Width * scale));
                    int drawHeight = Math.Max(1, (int)(thumbnail.Height * scale));

                    DrawTexture(thumbnail, new Rectangle((Width - drawWidth) / 2, (Height - drawHeight) / 2,
                        drawWidth, drawHeight), Color.White);
                }
                else if (!string.IsNullOrEmpty(PlaceholderText))
                {
                    string placeholderText = Renderer.GetSafeString(PlaceholderText, PLACEHOLDER_FONT_INDEX);
                    Vector2 textSize = Renderer.GetTextDimensions(placeholderText, PLACEHOLDER_FONT_INDEX);

                    DrawStringWithShadow(placeholderText, PLACEHOLDER_FONT_INDEX,
                        new Vector2((Width - (int)textSize.X) / 2, (Height - (int)textSize.Y) / 2),
                        UISettings.ActiveSettings.TextColor);
                }

                DrawChildren(gameTime);

                if (DrawBorders)
                    DrawPanelBorders();
            }
        }
    }
}
