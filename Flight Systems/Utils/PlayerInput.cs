using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using System.Collections.Generic;
using System.Text;

namespace IngameScript.Utils
{
    class PlayerInput
    {
        /// <summary>
        /// Only allow player input when MainState = Idle
        /// so gyro lock won't interfere with gyro override from flight systems
        /// </summary>
        /// 

        IMyShipController controller;
        float DeadZone;

        class GyroSnap { public bool Over; public float P, Y, R; }
        readonly Dictionary<long, GyroSnap> heldGyros = new Dictionary<long, GyroSnap>();
        readonly List<long> gyroDone = new List<long>();
        public bool GyrosHeld { get { return heldGyros.Count > 0; } }

        public PlayerInput(List<IMyShipController> controllers, float deadZone = 0.1f)
        {
            DeadZone = deadZone;
        }

        public void OcupiedController(List<IMyShipController> controllers)
        {
            foreach (var block in controllers)
            {
                if (block.IsUnderControl)
                    this.controller = block;
            }
        }

        // Keen's IMyShipController.ControlThrusters / IsMainCockpit setters silently no-op when another seat
        // on the grid is main. SetValueBool uses the terminal property path, which writes the private fields.
        static void SetThrusters(IMyShipController c, bool on) { c.SetValueBool("ControlThrusters", on); }
        static void SetWheels(IMyShipController c, bool on) { c.SetValueBool("ControlWheels", on); }
        static void SetMain(IMyShipController c, bool on) { c.SetValueBool("MainCockpit", on); }

        // The empty seats become main so the occupied seat cannot fly. Call this only while that hold is on.
        public void HoldSeat(List<IMyShipController> controllers)
        {
            IMyShipController spare = null;
            foreach (var block in controllers)
            {
                if (block.IsUnderControl)
                    this.controller = block;
                else if (spare == null && block.CanControlShip)
                    spare = block;
            }
            if (spare != null)
                SetMain(spare, true);
            PrepareController();
        }

        void PrepareController()
        {
            if (controller == null)
                return;
            SetThrusters(controller, false);
            SetWheels(controller, false);
        }

        public void ResetControllers(List<IMyShipController> controllers)
        {
            foreach (var c in controllers)
                SetMain(c, false);
            if (controller == null) return;
            SetThrusters(controller, true);
            SetWheels(controller, true);
        }

        // Menu gyro hold: override on, zero rates. First call snapshots prior override/rates for restore.
        // Call only while Flight Systems is Idle so cruise/land/GPS gyro overrides are not clobbered.
        public void LockGyros(List<IMyGyro> gyros)
        {
            if (gyros == null) return;
            foreach (var g in gyros)
            {
                if (g == null || g.Closed) continue;
                if (!heldGyros.ContainsKey(g.EntityId))
                {
                    heldGyros[g.EntityId] = new GyroSnap
                    {
                        Over = g.GyroOverride,
                        P = g.Pitch,
                        Y = g.Yaw,
                        R = g.Roll
                    };
                }
                g.Pitch = 0f;
                g.Yaw = 0f;
                g.Roll = 0f;
                g.GyroOverride = true;
            }
        }

        // Restore each gyro's prior override and rates. Retries until values take or the block is gone.
        public bool UnlockGyros(IMyGridTerminalSystem gts)
        {
            if (heldGyros.Count == 0) return false;
            gyroDone.Clear();
            foreach (var kv in heldGyros)
            {
                var g = gts.GetBlockWithId(kv.Key) as IMyGyro;
                if (g == null || g.Closed) { gyroDone.Add(kv.Key); continue; }
                var s = kv.Value;
                g.Pitch = s.P;
                g.Yaw = s.Y;
                g.Roll = s.R;
                g.GyroOverride = s.Over;
                if (g.GyroOverride == s.Over && g.Pitch == s.P && g.Yaw == s.Y && g.Roll == s.R)
                    gyroDone.Add(kv.Key);
            }
            foreach (var id in gyroDone) heldGyros.Remove(id);
            return heldGyros.Count > 0;
        }

        // Storage: G|id|over|p|y|r
        public void AppendGyroStorage(StringBuilder sb)
        {
            foreach (var kv in heldGyros)
            {
                var s = kv.Value;
                sb.Append("\nG|").Append(kv.Key).Append('|').Append(s.Over ? 1 : 0)
                    .Append('|').Append(s.P.ToString("R").Replace(',', '.'))
                    .Append('|').Append(s.Y.ToString("R").Replace(',', '.'))
                    .Append('|').Append(s.R.ToString("R").Replace(',', '.'));
            }
        }

        public void LoadGyroLine(string line)
        {
            if (line == null || !line.StartsWith("G|")) return;
            string[] p = line.Split('|');
            long id;
            if (p.Length < 6 || !long.TryParse(p[1], out id)) return;
            float pitch, yaw, roll;
            if (!TryF(p[3], out pitch) || !TryF(p[4], out yaw) || !TryF(p[5], out roll)) return;
            heldGyros[id] = new GyroSnap { Over = p[2] == "1", P = pitch, Y = yaw, R = roll };
        }

        static bool TryF(string s, out float f)
        {
            f = 0f;
            s = (s ?? "").Trim();
            string sep = 1.5f.ToString();
            char dec = sep.Length >= 3 ? sep[1] : '.';
            s = s.Replace('.', dec).Replace(',', dec);
            return float.TryParse(s, out f);
        }

        public bool W() => controller.MoveIndicator.Z < - DeadZone;
        public bool S() => controller.MoveIndicator.Z > DeadZone;
        public bool A() => controller.MoveIndicator.X < -DeadZone;
        public bool D() => controller.MoveIndicator.X > DeadZone;
        public bool E() => controller.RollIndicator > DeadZone;
        public bool Q() => controller.RollIndicator < -DeadZone;
        public bool Space() => controller.MoveIndicator.Y > DeadZone;
        public bool C() => controller.MoveIndicator.Y < - DeadZone;
    }
}
