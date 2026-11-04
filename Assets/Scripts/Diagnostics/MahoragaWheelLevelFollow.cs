using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    [DefaultExecutionOrder(150)]
    public sealed class MahoragaWheelLevelFollow : MonoBehaviour
    {
        public Transform head;
        public Transform character;
        public float heightAboveHeadBone = 0.5f;
        public float forwardOffset;
        public float lateralOffset;
        public MahoragaWheelPlacementProfile placementProfile;
        [Min(0.01f)] public float placementScale = 1f;

        private bool previewActive;
        private MahoragaWheelPlacement previewPlacement;
        private float spin;

        public MahoragaWheelPlacement SavedPlacement => placementProfile != null
            ? placementProfile.placement
            : new MahoragaWheelPlacement(heightAboveHeadBone, forwardOffset, lateralOffset);

        public MahoragaWheelPlacement EffectivePlacement => previewActive ? previewPlacement : SavedPlacement;

        public Vector3 ExpectedPosition
        {
            get
            {
                var placement = EffectivePlacement;
                return head.position + placementScale * (character.up * placement.height
                    + character.forward * placement.forward
                    + character.right * placement.lateral);
            }
        }

        public Quaternion ExpectedRotation => Quaternion.AngleAxis(spin, character.up)
            * Quaternion.LookRotation(character.up, character.forward);

        public void SetSpin(float degrees) { spin = degrees; }

        public void PreviewPlacement(MahoragaWheelPlacement placement)
        {
            previewPlacement = placement.Clamped();
            previewActive = true;
            ApplyNow();
        }

        public void ClearPlacementPreview()
        {
            previewActive = false;
            ApplyNow();
        }

        public void ApplyNow()
        {
            if (head == null || character == null)
            {
                return;
            }

            transform.SetPositionAndRotation(ExpectedPosition, ExpectedRotation);
        }

        private void LateUpdate()
        {
            ApplyNow();
        }
    }
}
