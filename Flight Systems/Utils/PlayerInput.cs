using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using System.Collections.Generic;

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
