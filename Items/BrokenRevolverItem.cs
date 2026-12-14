using UnityEngine;

namespace SonOfCompany_CustomPatches.Items
{
    /// <summary>
    /// Dedicated GrabbableObject component for Broken Revolver scrap.
    /// Completely separate from PiggyVarietyMod's RevolverItem so it has
    /// zero revolver mechanics, zero ammo/cylinder logic, and zero gun UI.
    /// </summary>
    public class BrokenRevolverItem : GrabbableObject
    {
        public override void Start()
        {
            base.Start();
            if (string.IsNullOrEmpty(customGrabTooltip))
            {
                customGrabTooltip = "Pick up Broken Revolver : [E]";
            }
        }

        public override void ItemActivate(bool used, bool buttonDown = true)
        {
            // No-op: Broken Revolver cannot fire or activate
        }

        public override void ItemInteractLeftRight(bool right)
        {
            // No-op: Broken Revolver has no secondary action
        }

        public override void SetControlTipsForItem()
        {
            if (IsOwner && HUDManager.Instance != null)
            {
                // Passing holdingItem: true already populates line 0 with "Drop <itemName> : [G]".
                // Pass an empty array so no extra lines or duplicate Drop tip appear.
                HUDManager.Instance.ClearControlTips();
                HUDManager.Instance.ChangeControlTipMultiple(
                    System.Array.Empty<string>(),
                    holdingItem: true,
                    itemProperties
                );
            }
        }

        // Dedicated dummy methods (separate from normal RevolverItem) - all no-op by design so
        // any external inspection or reflection call cannot trigger real revolver cylinder/reload behavior.
        public void BrokenReload() { }
        public void BrokenOpenCylinder() { }
        public void BrokenCloseCylinder() { }
        public void BrokenSpinCylinder() { }
        public void BrokenShoot() { }
        public void BrokenCheckAmmo() { }
    }
}
