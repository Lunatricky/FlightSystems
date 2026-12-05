using IngameScript.Enums;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using System;
using System.Collections.Generic;
using System.Text;
using VRage.Game;
using VRage.Game.ModAPI.Ingame.Utilities;
using VRage.Game.GUI.TextPanel;
using VRageMath;

namespace IngameScript.Domain
{
    public class GridContext
    {
        // While text panels are on, reload must not put a painted surface back on script.
        public static bool PaintAsText;

        IMyGridTerminalSystem gridTS;
        IMyProgrammableBlock me;

        string gridName,
            ignoreTag,
            lcd1Tag,
            lcd2Tag,
            lcdMenuTag,
            cockpitTag,
            backupTag;

        Dictionary<long, CockpitSpriteIni> cockpitSpriteInis = new Dictionary<long, CockpitSpriteIni>();
        bool cockpitIniChanged;
        public SurfaceSnap Snaps;

        StringBuilder errorMessage;

        double gridHeight,
            gridLength;

        IMyRemoteControl controller;
        IMyBatteryBlock backupBattery;

        ShipType shipType;

        List<IMyTerminalBlock> unfilteredBlocks = new List<IMyTerminalBlock>();
        List<IMyFunctionalBlock> controlledBlocks = new List<IMyFunctionalBlock>(),
            controlledToolBlocks = new List<IMyFunctionalBlock>();
        List<IMyShipConnector> connectors = new List<IMyShipConnector>();
        List<IMyLandingGear> gears = new List<IMyLandingGear>();
        List<IMyGasTank> tanks = new List<IMyGasTank>(),
            h2Tanks = new List<IMyGasTank>();
        List<IMyBatteryBlock> batteries = new List<IMyBatteryBlock>();
        List<IMyRadioAntenna> antennas = new List<IMyRadioAntenna>();
        List<IMyShipController> controllers = new List<IMyShipController>(),
            cockpits = new List<IMyShipController>();

        List<IMyThrust> thrusters = new List<IMyThrust>(),
            breakingThrusters = new List<IMyThrust>(),
            forwardThrusters = new List<IMyThrust>(),
            upwardThrusters = new List<IMyThrust>(),
            ionThrusters = new List<IMyThrust>(),
            atmoThrusters = new List<IMyThrust>(),
            hydroThrusters = new List<IMyThrust>();

        List<IMyGyro> gyros = new List<IMyGyro>();
        List<IMyCameraBlock> cameras = new List<IMyCameraBlock>();
        List<long> ownGridIds = new List<long>();
        IMyCameraBlock rayCamera;



        List<IMyTextSurface> lcds1 = new List<IMyTextSurface>(),
            lcds2 = new List<IMyTextSurface>(),
            lcdsMenu = new List<IMyTextSurface>();
        IniContext screenIni;
        bool sawMenuColor,
            sawLcd1Color;
        Color menuFont,
            menuBack,
            lcd1Font,
            lcd1Back;

        List<IMyTextSurface> surfaces = new List<IMyTextSurface>();

        public GridContext(IMyGridTerminalSystem grid, IMyProgrammableBlock me)
        {
            errorMessage = new StringBuilder();
            GridTS = grid;
            Me = me;
            IsLG = Me.CubeGrid.GridSizeEnum == MyCubeSize.Large;
            var tempGridName = Me.CubeGrid.CustomName;
            if (!Hlp.W(tempGridName) && !tempGridName.Contains(" Grid "))
                GridName = tempGridName;
            else GridName = "temp";
        }

        public void Setup(IniContext ic)
        {
            screenIni = ic;
            var blocks = new List<IMyTerminalBlock>();

            Controllers.Clear();
            Cockpits.Clear();
            Controller = null;

            Thrusters.Clear();
            Gyros.Clear();
            Gears.Clear();
            cameras.Clear();
            ownGridIds.Clear();
            rayCamera = null;

            Antennas.Clear();

            ignoreTag = ic.IgnoreTag;
            lcd1Tag = ic.Lcd1Tag;
            lcd2Tag = ic.Lcd2Tag;
            lcdMenuTag = ic.LcdMenuTag;
            cockpitTag = ic.CockpitTag;
            backupTag = ic.BackupBatteryTag;

            GetSameConstructBlocks(blocks, ignoreTag);

            foreach (var block in blocks)
            {
                RememberGrid(block.CubeGrid.EntityId);

                if (IsBlockType<IMyRemoteControl>(block) != null)
                {
                    var remote = (IMyRemoteControl)block;
                    remote.SetValueBool("ControlThrusters", true);
                    remote.SetValueBool("MainCockpit", false);
                    var remoteName = remote.CustomName;
                    if (Controller == null && remoteName != null && remoteName.IndexOf(ic.ControllerTag, Hlp.OC) >= 0)
                        Controller = remote;
                    Controllers.Add(remote);
                }
                else if (IsBlockType<IMyCockpit>(block) != null)
                {
                    var cockpit = (IMyCockpit)block;
                    if (cockpit.CanControlShip)
                    {
                        cockpit.SetValueBool("ControlThrusters", true);
                        cockpit.SetValueBool("MainCockpit", false);
                        Cockpits.Add(cockpit);
                        Controllers.Add(cockpit);
                    }
                }
                else if (IsBlockType<IMyThrust>(block) != null)
                {
                    if (block.CubeGrid != Me.CubeGrid) continue;
                    Add(Thrusters, block); 
                    
                    var subtypeName = block.BlockDefinition.SubtypeName.ToLower();
                    if (subtypeName.Contains("ion")) Add(ionThrusters, block);
                    else if (subtypeName.Contains("atmo")) Add(atmoThrusters, block);
                    else if (subtypeName.Contains("hydro")) Add(hydroThrusters, block);
                }
                else if (IsBlockType<IMyGyro>(block) != null)
                {
                    if (block.CubeGrid != Me.CubeGrid) continue;
                    Add(Gyros, block);
                }
                else if (IsBlockType<IMyLandingGear>(block) != null)
                    Add(Gears, block);
                else if (IsBlockType<IMyCameraBlock>(block) != null)
                    cameras.Add((IMyCameraBlock)block);
                else if (ic.ControlAntennas && IsBlockType<IMyRadioAntenna>(block) != null)
                {
                    var antenna = (IMyRadioAntenna)block;
                    Antennas.Add(antenna);
                    if (Hlp.E(antenna.HudText)) antenna.HudText = GridName;
                }
                else
                    unfilteredBlocks.Add(block);
            }

            if (Controller == null)
            {
                foreach (IMyTerminalBlock c in Controllers)
                {
                    if (IsBlockType<IMyRemoteControl>(c) != null)
                    {
                        Controller = (IMyRemoteControl)c;
                        break;
                    }
                }
            }

            if (Controller == null)
            {
                ControllerErrorMessage();
                return;
            }

            if (AtmoThrusters.Count + HydroThrusters.Count + IonThrusters.Count == 0)
            {
                ThrusterErrorMessage();
                return;
            }
            else if (HydroThrusters.Count + IonThrusters.Count == 0) ShipType = ShipType.Atmo;
            else if (AtmoThrusters.Count + HydroThrusters.Count == 0) ShipType = ShipType.Space;
            else ShipType = ShipType.Interplanetary;

            var tempGridName = Me.CubeGrid.CustomName;
            if (!Hlp.W(tempGridName) && !tempGridName.Contains(" Grid "))
                GridName = tempGridName;
            else GridName = ShipType.ToString();

            ReloadGridHeight();
            if (Thrusters.Count > 0) ReloadThrusters();
            RememberGrid(Me.CubeGrid.EntityId);
            PickRayCamera(ic.RayCameraTag);
        }

        void RememberGrid(long id)
        {
            for (int i = 0; i < ownGridIds.Count; i++)
            {
                if (ownGridIds[i] == id)
                    return;
            }
            ownGridIds.Add(id);
        }

        void PickRayCamera(string tag)
        {
            rayCamera = null;
            IMyCameraBlock forward = null;
            for (int i = 0; i < cameras.Count; i++)
            {
                var cam = cameras[i];
                if (Hlp.D(cam))
                    continue;

                var name = cam.CustomName ?? "";
                if (!Hlp.E(tag) && name.Contains(tag))
                {
                    rayCamera = cam;
                    break;
                }

                if (forward == null && Controller != null && cam.Orientation.Forward == Controller.Orientation.Forward)
                    forward = cam;
            }

            if (rayCamera == null)
                rayCamera = forward;
            if (rayCamera != null)
                rayCamera.Enabled = true;
        }

        // Same ray tag. Already facing gravity, within RaycastConeLimit radians. Do not aim the forward camera.
        public IMyCameraBlock FindDownCamera(string tag, Vector3D gravity)
        {
            if (Hlp.E(tag) || gravity.LengthSquared() < 1e-6)
                return null;

            var down = Vector3D.Normalize(gravity);
            for (int i = 0; i < cameras.Count; i++)
            {
                var cam = cameras[i];
                if (Hlp.D(cam) || !cam.Enabled || !cam.IsFunctional)
                    continue;
                var name = cam.CustomName ?? "";
                if (!name.Contains(tag))
                    continue;
                if (cam.WorldMatrix.Forward.Dot(down) + 1e-3 >= Math.Cos(cam.RaycastConeLimit))
                    return cam;
            }
            return null;
        }

        public bool IsOwnGrid(long entityId)
        {
            for (int i = 0; i < ownGridIds.Count; i++)
            {
                if (ownGridIds[i] == entityId)
                    return true;
            }
            return false;
        }

        private void ControllerErrorMessage()
        {
            ErrorMessage.AppendLine("===============================");
            ErrorMessage.AppendLine("No Remote Control block found!");
            ErrorMessage.AppendLine("Place a RC on the grid facing forward, or name a RC with Reference in it's name,");
            ErrorMessage.AppendLine("facing forward, in case you need RCs in different directions.");
            ErrorMessage.AppendLine("===============================");
        }

        private void ThrusterErrorMessage()
        {
            ErrorMessage.AppendLine("===============================");
            ErrorMessage.AppendLine("No Thruster blocks found!");
            ErrorMessage.AppendLine("Place Thrusters on the grid.");
            ErrorMessage.AppendLine("===============================");
        }

        private T IsBlockType<T>(IMyTerminalBlock block) where T : class
        {
            return block is T ? (T) block: null;
        }

        private void Add<T>(List<T>blocks, IMyTerminalBlock block)
        {
            blocks.Add((T)block);
        }

        void ReloadGridHeight()
        {
            var up = Base6Directions.GetIntVector(Controller.Orientation.Up);
            var size = Me.CubeGrid.Max - Me.CubeGrid.Min + Vector3I.One;
            int blocks = Math.Abs(size.X * up.X + size.Y * up.Y + size.Z * up.Z);
            GridHeight = blocks * Me.CubeGrid.GridSize;

            var gravity = Controller.GetNaturalGravity();
            if (gravity.LengthSquared() < 1e-6)
            {
                GridLength = 0;
                return;
            }

            // Length along forward, once per grid reload. Tick clearance must not rebuild the box.
            var fwd = Base6Directions.GetIntVector(Controller.Orientation.Forward);
            GridLength = Math.Abs(size.X * fwd.X + size.Y * fwd.Y + size.Z * fwd.Z) * Me.CubeGrid.GridSize;
        }

        void ReloadThrusters()
        {
            ForwardThrusters.Clear();
            BreakingThrusters.Clear();
            UpwardThrusters.Clear();

            foreach (var thruster in Thrusters)
            {
                // Thrusters that push the ship forward
                if (thruster.Orientation.Forward == Base6Directions.GetOppositeDirection(Controller.Orientation.Forward))
                    ForwardThrusters.Add(thruster);

                // Thrusters that push the ship backward
                else if (thruster.Orientation.Forward == Controller.Orientation.Forward)
                    BreakingThrusters.Add(thruster);

                // Thrusters that push the ship upwards
                else if (thruster.Orientation.Forward == Base6Directions.GetOppositeDirection(Controller.Orientation.Up))
                    UpwardThrusters.Add(thruster);
            }
        }

        List<IMyTerminalBlock> lcdProviders = new List<IMyTerminalBlock>();

        void FetchLcdProviders()
        {
            lcdProviders.Clear();
            GridTS.GetBlocksOfType<IMyTextSurfaceProvider>(lcdProviders, b => b.IsSameConstructAs(Me));

            foreach (var block in lcdProviders)
            {
                var panel = block as IMyTextPanel;
                if (panel != null)
                    panel.Enabled = true;
            }
        }

        public bool SyncTaggedCockpitIni()
        {
            cockpitIniChanged = false;
            FetchLcdProviders();

            var seenCockpits = new List<long>();
            foreach (var block in lcdProviders)
            {
                var cockpit = block as IMyCockpit;
                if (cockpit == null)
                    continue;

                var name = block.CustomName ?? "";
                if (Hlp.E(cockpitTag) || !name.Contains(cockpitTag))
                    continue;

                seenCockpits.Add(cockpit.EntityId);
                cockpitIniChanged |= GetCockpitSpriteIni(cockpit).Sync(cockpit);
            }

            PruneCockpitSpriteInis(seenCockpits);
            return cockpitIniChanged;
        }

        public GridContext ReloadLCDs()
        {
            Lcds1.Clear();
            Lcds2.Clear();
            lcdsMenu.Clear();
            sawMenuColor = false;
            sawLcd1Color = false;
            cockpitIniChanged = false;

            FetchLcdProviders();

            var seenCockpits = new List<long>();

            foreach (var block in lcdProviders)
            {
                var provider = (IMyTextSurfaceProvider)block;
                var name = block.CustomName ?? "";

                var cockpit = block as IMyCockpit;
                if (cockpit != null)
                {
                    if (!Hlp.E(cockpitTag) && name.Contains(cockpitTag))
                    {
                        seenCockpits.Add(cockpit.EntityId);
                        BindTaggedCockpit(cockpit);
                    }
                    continue;
                }

                var tagged1 = !Hlp.E(lcd1Tag) && name.Contains(lcd1Tag);
                var tagged2 = !Hlp.E(lcd2Tag) && name.Contains(lcd2Tag);
                var taggedS = !Hlp.E(lcdMenuTag) && name.Contains(lcdMenuTag);

                if (tagged1 || tagged2 || taggedS)
                {
                    if (tagged1) AddAllSurfaces(provider, Lcds1, true);
                    if (tagged2) AddAllSurfaces(provider, Lcds2, true);
                    if (taggedS) AddAllSurfaces(provider, lcdsMenu, true);
                }
            }

            PruneCockpitSpriteInis(seenCockpits);

            lcdsMenu.Add(Me.GetSurface(0));

            if (screenIni != null)
            {
                if (sawMenuColor)
                    screenIni.SeedScreenColors(menuFont, menuBack);
                else if (sawLcd1Color)
                    screenIni.SeedScreenColors(lcd1Font, lcd1Back);
            }

            CleanSurfaces(Lcds1);
            CleanSurfaces(Lcds2);
            CleanSurfaces(lcdsMenu);
            return this;
        }

        // Menu on the occupied seat only. Menu=: missing key = -1 auto (surface 0 while open),
        // n = that surface while open, empty = never on this seat. Replaces lcdsMenu for this
        // session when the seat is used (ReloadLCDs restores tags / PB screen).
        public bool BindOccupiedMenuSeat(IMyShipController seat)
        {
            var sp = seat as IMyTextSurfaceProvider;
            if (seat == null || sp == null || sp.SurfaceCount <= 0)
            {
                ReleaseBorrowed();
                if (lcdsMenu.Count == 0)
                    lcdsMenu.Add(Me.GetSurface(0));
                return false;
            }

            int menuVal = CockpitSpriteIni.ReadMenuSlot(seat.CustomData ?? "", sp.SurfaceCount);
            if (menuVal == -2)
            {
                ReleaseBorrowed();
                if (lcdsMenu.Count == 0)
                    lcdsMenu.Add(Me.GetSurface(0));
                CleanSurfaces(lcdsMenu);
                return lcdsMenu.Count > 0;
            }

            int slot = menuVal == -1 ? 0 : menuVal;
            var surface = (slot >= 0 && slot < sp.SurfaceCount) ? sp.GetSurface(slot) : null;
            if (surface == null)
            {
                ReleaseBorrowed();
                if (lcdsMenu.Count == 0)
                    lcdsMenu.Add(Me.GetSurface(0));
                return false;
            }

            if (Snaps != null)
                Snaps.Borrow(seat.EntityId, slot, surface, GridTS);

            lcdsMenu.Clear();
            AddSurface(sp, slot, lcdsMenu, true);
            if (lcdsMenu.Count == 0)
                lcdsMenu.Add(surface);
            CleanSurfaces(lcdsMenu);
            return lcdsMenu.Count > 0;
        }

        public void ReleaseBorrowed()
        {
            if (Snaps != null)
                Snaps.ReleaseAll(GridTS);
        }

        public void WriteCockpitSlot(IMyCockpit cockpit, string key, int index)
        {
            if (Hlp.D(cockpit))
                return;
            GetCockpitSpriteIni(cockpit).WriteSlot(cockpit, key, index);
        }

        CockpitSpriteIni GetCockpitSpriteIni(IMyCockpit cockpit)
        {
            CockpitSpriteIni cfg;
            if (!cockpitSpriteInis.TryGetValue(cockpit.EntityId, out cfg) || cfg == null)
            {
                cfg = new CockpitSpriteIni();
                cockpitSpriteInis[cockpit.EntityId] = cfg;
            }
            return cfg;
        }

        void BindTaggedCockpit(IMyCockpit cockpit)
        {
            CockpitSpriteIni cfg = GetCockpitSpriteIni(cockpit);
            cockpitIniChanged |= cfg.Sync(cockpit);

            int surfaceCount = cockpit.SurfaceCount, index;
            if (CockpitSpriteIni.TryParseSlot(cfg.Lcd1, surfaceCount, out index))
                AddSurface(cockpit, index, Lcds1, true);
            if (CockpitSpriteIni.TryParseSlot(cfg.Lcd2, surfaceCount, out index))
                AddSurface(cockpit, index, Lcds2, true);
            if (CockpitSpriteIni.TryParseSlot(cfg.LcdMenu, surfaceCount, out index))
                AddSurface(cockpit, index, lcdsMenu, true);
        }

        void PruneCockpitSpriteInis(List<long> seen)
        {
            if (cockpitSpriteInis.Count == seen.Count)
                return;

            var remove = new List<long>();
            foreach (var kv in cockpitSpriteInis)
            {
                if (!seen.Contains(kv.Key))
                    remove.Add(kv.Key);
            }

            for (int i = 0; i < remove.Count; i++)
                cockpitSpriteInis.Remove(remove[i]);
        }

        public GridContext PaintAllScreens(IniContext ic)
        {
            var providers = new List<IMyTextSurfaceProvider>();
            GridTS.GetBlocksOfType(providers, p =>
                ((IMyTerminalBlock)p).IsSameConstructAs(Me));

            foreach (var provider in providers)
            {
                var block = (IMyTerminalBlock)provider;
                string name = block.CustomName ?? "", data = block.CustomData ?? "";
                if (!Hlp.E(ignoreTag) && (name.Contains(ignoreTag) || data.Contains(ignoreTag)) && block != Me)
                    continue;

                var panel = block as IMyTextPanel;
                if (panel != null)
                    panel.Enabled = true;
                for (int i = 0; i < provider.SurfaceCount; i++)
                {
                    var s = provider.GetSurface(i);
                    if (s == null) continue;
                    PaintLCD(s, ic);
                }
            }
            return this;
        }

        static void PaintLCD(IMyTextSurface s, IniContext ic)
        {
            var n = s.Name ?? "";
            var bg = (ic.TransparentLCD && n.ToLower().Contains("transparent"))
                ? Color.Black
                : ic.LcdBackgroundColor;
            var fg = ic.LcdFontColor;

            // Do not toggle ContentType: TEXT→SCRIPT→restore blanks cockpit/PB sprite surfaces.
            s.BackgroundColor = bg;
            s.FontColor = fg;
            s.ScriptBackgroundColor = bg;
            s.ScriptForegroundColor = fg;
        }

        void AddAllSurfaces(IMyTextSurfaceProvider provider, List<IMyTextSurface> dest, bool setupSurface)
        {
            for (int i = 0; i < provider.SurfaceCount; i++)
                AddSurface(provider, i, dest, setupSurface);
        }

        void AddSurface(IMyTextSurfaceProvider provider, int index, List<IMyTextSurface> dest, bool setupSurface)
        {
            var surface = provider.GetSurface(index);
            if (surface == null) return;

            if (screenIni != null && screenIni.NeedsColorSeed)
            {
                if (dest == lcdsMenu && !sawMenuColor)
                {
                    menuFont = surface.FontColor;
                    menuBack = surface.BackgroundColor;
                    sawMenuColor = true;
                }
                else if (dest == lcds1 && !sawLcd1Color)
                {
                    lcd1Font = surface.FontColor;
                    lcd1Back = surface.BackgroundColor;
                    sawLcd1Color = true;
                }
            }

            if (setupSurface) SetupSurface(surface);
            dest.Add(surface);
        }

        static IMyTextSurface SetupSurface(IMyTextSurface surface, float fontSize = 1.7f)
        {
            if (PaintAsText)
            {
                if (surface.ContentType != ContentType.TEXT_AND_IMAGE)
                    surface.ContentType = ContentType.TEXT_AND_IMAGE;
                return surface;
            }

            surface.ContentType = ContentType.SCRIPT;
            surface.Script = "";
            surface.Font = "DEBUG";
            surface.FontSize = fontSize;
            surface.Alignment = TextAlignment.LEFT;
            return surface;
        }

        public GridContext ReloadConnectors()
        {
            // Connectors, Tanks & Batteries (own construct only)
            GetSameConstructBlocks(Connectors, ignoreTag);
            SetConnectors();

            return this;
        }

        public GridContext ReloadTanks()
        {
            GetSameConstructBlocks(Tanks, ignoreTag);

            return this;
        }

        public GridContext ReloadH2Tanks()
        {
            GetSameConstructBlocks(Tanks, ignoreTag);
            H2Tanks.Clear();

            foreach (var tank in Tanks)
            {
                if (IsHydrogenTank(tank))
                    H2Tanks.Add(tank);
            }
            return this;
        }

        public GridContext ReloadBatteries()
        {
            GetSameConstructBlocks(Batteries, ignoreTag);

            // Backup Battery
            if (Hlp.D(BackupBattery))
            {
                foreach (var battery in Batteries)
                {
                    if (!battery.Closed && battery.CustomName.ToLower().Contains(backupTag.ToLower()))
                    {
                        BackupBattery = battery;
                        break;
                    }
                }
                Batteries.Remove(BackupBattery);
            }

            if ((Hlp.D(BackupBattery)) && Batteries.Count > 1)
            { 
                foreach (var battery in Batteries)
                {
                    if (Me.CubeGrid == battery.CubeGrid)
                    {
                        BackupBattery = battery;
                        BackupBattery.CustomName = BackupBattery.CustomName + " " + backupTag;
                        return this;
                    }
                }
            }

            return this;
        }

        public GridContext ReloadControlledBlocks(string dockGroupTag, string overrideBlockTag = "")
        {
            ControlledBlocks.Clear();

            var group = GridTS.GetBlockGroupWithName(dockGroupTag);

            if (ControlledBlocks.Count == 0 && group != null)
            {
                var blocksGroup = new List<IMyFunctionalBlock>();
                group.GetBlocksOfType(blocksGroup);
                ControlledBlocks.AddList(blocksGroup);
            }
            else
            {
                ReloadControlledBlocks();
                ControlledBlocks.AddList(ReloadOverrideGroup(overrideBlockTag));
                ControlledBlocks.Remove(Me);
            }
            return this;
        }

        List<IMyFunctionalBlock> ReloadOverrideGroup(string overrideBlockTag)
        {
            var OverrideBlocks = new List<IMyFunctionalBlock>();
            GridTS.GetBlocksOfType(OverrideBlocks, block =>
                block.IsSameConstructAs(Me) && (!block.CustomData.Contains("Flight Systems")) &&
                (block.CustomName.Contains(overrideBlockTag) || block.CustomData.Contains(overrideBlockTag))
                //TODO improve this!
            );
            return OverrideBlocks;
        }

        void SetConnectors()
        {
            foreach (var connector in Connectors)
            {
                connector.IsParkingEnabled = false;
                connector.PullStrength = 0.00005f;
            }
        }

        void ReloadControlledBlocks()
        {
            ControlledBlocks.Clear();
            ControlledToolBlocks.Clear();

            AddBlocks<IMyShipToolBase>(ControlledToolBlocks);
            AddBlocks<IMyThrust>(ControlledBlocks);
            AddBlocks<IMyMechanicalConnectionBlock>(ControlledBlocks);
            AddBlocks<IMyReflectorLight>(ControlledBlocks);
            AddBlocks<IMySearchlight>(ControlledBlocks);
            AddBlocks<IMySensorBlock>(ControlledBlocks);
            AddBlocks<IMyLaserAntenna>(ControlledBlocks);
            AddBlocks<IMyRadioAntenna>(ControlledBlocks);
            AddBlocks<IMyBeacon>(ControlledBlocks);
            AddBlocks<IMyOreDetector>(ControlledBlocks);
            AddBlocks<IMyTextPanel>(ControlledBlocks);
            AddBlocks<IMyEmotionControllerBlock>(ControlledBlocks);
            AddBlocks<IMyProgrammableBlock>(ControlledBlocks);
        }

        void AddBlocks<T>(List<IMyFunctionalBlock> blocks) where T : class, IMyFunctionalBlock
        {
            var tempList = new List<T>();

            GridTS.GetBlocksOfType(tempList, tempBlock =>
                tempBlock.IsSameConstructAs(Me) &&
                !tempBlock.CustomName.Contains(ignoreTag) &&
                !tempBlock.CustomData.Contains(ignoreTag) &&
                !tempBlock.CustomName.Contains(lcdMenuTag)
            );

            foreach (var block in tempList)
                blocks.Add(block);
        }

        bool IsHydrogenTank(IMyGasTank tank)
        {
            return tank.BlockDefinition.SubtypeName
                .IndexOf("Hydrogen", Hlp.OC) >= 0;
        }

        public ShipType ShipType
        {
            get
            {
                return shipType;
            }

            set
            {
                shipType = value;
            }
        }

        public IMyGridTerminalSystem GridTS
        {
            get
            {
                return gridTS;
            }

            set
            {
                gridTS = value;
            }
        }

        public IMyProgrammableBlock Me
        {
            get
            {
                return me;
            }

            set
            {
                me = value;
            }
        }

        public bool IsLG { get; }

        public string GridName
        {
            get
            {
                return gridName;
            }

            set
            {
                gridName = value;
            }
        }

        public double GridHeight
        {
            get
            {
                return gridHeight;
            }

            set
            {
                gridHeight = value;
            }
        }

        public double GridLength
        {
            get
            {
                return gridLength;
            }

            set
            {
                gridLength = value;
            }
        }

        public IMyRemoteControl Controller
        {
            get
            {
                return controller;
            }

            set
            {
                controller = value;
            }
        }

        IMyBatteryBlock BackupBattery
        {
            get
            {
                return backupBattery;
            }

            set
            {
                backupBattery = value;
            }
        }

        List<IMyFunctionalBlock> ControlledBlocks => controlledBlocks;
        List<IMyFunctionalBlock> ControlledToolBlocks => controlledToolBlocks;
        public List<IMyShipConnector> Connectors => connectors;
        List<IMyGasTank> Tanks => tanks;
        public List<IMyGasTank> H2Tanks => h2Tanks;
        public List<IMyBatteryBlock> Batteries => batteries;
        public List<IMyRadioAntenna> Antennas => antennas;
        public List<IMyShipController> Controllers => controllers;
        public List<IMyShipController> Cockpits => cockpits;
        public List<IMyThrust> Thrusters => thrusters;
        public List<IMyThrust> BreakingThrusters => breakingThrusters;
        public List<IMyThrust> ForwardThrusters => forwardThrusters;
        public List<IMyThrust> UpwardThrusters => upwardThrusters;
        List<IMyThrust> IonThrusters => ionThrusters;
        List<IMyThrust> AtmoThrusters => atmoThrusters;
        List<IMyThrust> HydroThrusters => hydroThrusters;
        public List<IMyGyro> Gyros => gyros;
        public List<IMyLandingGear> Gears => gears;
        public IMyCameraBlock RayCamera => rayCamera;
        public List<IMyTextSurface> Lcds1 => lcds1;
        public List<IMyTextSurface> Lcds2 => lcds2;
        public List<IMyTextSurface> LcdsMenu => lcdsMenu;
        public StringBuilder ErrorMessage => errorMessage;

        public void GetSameConstructBlocks<T>(List<T> list, string __ignoreTag = "") where T : class, IMyTerminalBlock
        {
            list.Clear();
            var hasIgnore = !Hlp.E(__ignoreTag);
            GridTS.GetBlocksOfType(list, block =>
                block.IsSameConstructAs(Me)
                && (!hasIgnore || !block.CustomName.Contains(__ignoreTag))
                && (!hasIgnore || !block.CustomData.Contains(__ignoreTag))
            );
        }

        public void GetOwnGridBlocks<T>(List<T> list, string __ignoreTag = "") where T : class, IMyTerminalBlock
        {
            list.Clear();
            var hasIgnore = !Hlp.E(__ignoreTag);
            GridTS.GetBlocksOfType(list, block =>
                block.CubeGrid == Me.CubeGrid
                && (!hasIgnore || !block.CustomName.Contains(__ignoreTag))
                && (!hasIgnore || !block.CustomData.Contains(__ignoreTag))
            );
        }


        public bool IsAnyConnectorConnected()
        {
            foreach (var connector in Connectors)
            {
                if (connector.Status == MyShipConnectorStatus.Connected)
                    return true;
            }
            return false;
        }

        public void SetBlocks(bool enabled, out bool isDockMode)
        {
            //Always turn tools OFF when dock/undock
            ControlledToolBlocks.ForEach(b => b.Enabled = false);

            //Toggle other blocks when dock/undock
            ControlledBlocks.ForEach(b => b.Enabled = enabled);

            isDockMode = !enabled;
        }
        public void KillThrusters(List<IMyThrust> thrusters) => thrusters.ForEach(b => b.Enabled = false);
        public void ResetThrusters(List<IMyThrust> thrusters)
        {
            for (int i = 0; i < thrusters.Count; i++)
            {
                var t = thrusters[i];
                if (Hlp.D(t))
                    continue;
                t.ThrustOverridePercentage = 0f;
                t.Enabled = true;
            }
        }

        public void ResetGyros()
        {
            foreach (var g in gyros)
            {
                g.Pitch = 0f;
                g.Yaw = 0f;
                g.Roll = 0f;
                g.GyroOverride = false;
                g.Enabled = true;
            }
        }

        public void StockpileTanks(bool stockpile)
        {
            foreach (var tank in Tanks)
            {
                if (tank != null && tank.IsFunctional)
                    tank.Stockpile = stockpile;
            }
        }

        public void ChargeBatteries()
        {
            if (BackupBattery != null)
            {
                BackupBattery.ChargeMode = ChargeMode.Auto;
                foreach (var battery in Batteries) battery.ChargeMode = ChargeMode.Recharge;
            }
        }

        public void AutoBatteries()
        {
            if (BackupBattery != null)
                BackupBattery.ChargeMode = ChargeMode.Recharge;

            foreach (var battery in Batteries)
                battery.ChargeMode = ChargeMode.Auto;
        }
        void CleanSurfaces(List<IMyTextSurface> lcds)
        {
            if (PaintAsText)
                return;

            foreach (var lcd in lcds)
            {
                lcd.ContentType = ContentType.SCRIPT;
                lcd.Script = "";
            }
        }
    }
}
