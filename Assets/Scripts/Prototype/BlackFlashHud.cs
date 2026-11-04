using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class BlackFlashHud : MonoBehaviour
    {
        public BlackFlashPunch source;
        public PunchAttack punch;
        public TMP_Text status, banner;
        public RectTransform progress, window;
        public Material blackMaterial, redMaterial;
        private float showUntil;
        public int PresentedCount { get; private set; }
        public BlackFlashBurst LastBurst { get; private set; }

        private void OnEnable()
        {
            if (source != null) source.Landed += OnLanded;
            if (banner != null) banner.gameObject.SetActive(false);
        }

        private void OnLanded(DamageResult result)
        {
            PresentedCount++;
            showUntil = Time.time + 0.8f;
            if (banner != null)
            {
                banner.text = "흑섬";
                banner.gameObject.SetActive(true);
            }
            Vector3 position = result.Target.transform.position + Vector3.up * 1.1f;
            position += (result.Attack.Attacker.position - result.Target.transform.position).normalized * 0.25f;
            LastBurst = BlackFlashBurst.Create(position, blackMaterial, redMaterial);
        }

        private void LateUpdate()
        {
            if (source == null || punch == null) return;
            if (banner != null && Time.time >= showUntil) banner.gameObject.SetActive(false);
            bool preparing = punch.IsAttacking && !punch.HasResolvedImpact;
            float fraction = preparing ? Mathf.Clamp01(punch.AttackElapsed / punch.WindupDuration) : 0f;
            if (progress != null) progress.anchorMax = new Vector2(fraction, 1f);
            if (window != null)
            {
                window.gameObject.SetActive(preparing);
                window.anchorMin = new Vector2(1f - Mathf.Clamp01(source.WindowSeconds / punch.WindupDuration), 0f);
            }
            if (status == null) return;
            if (Time.time < showUntil) status.text = "흑섬 적중!  " + source.LastDamage + " 피해";
            else if (preparing && source.TimingMatched) status.text = "주력 집중 성공 · 명중을 노리세요";
            else if (preparing && source.Attempted) status.text = "집중이 빨랐습니다 · 다음 펀치에 재시도";
            else if (preparing) status.text = "붉은 구간에서 오른쪽 클릭";
            else status.text = "주력 집중 · 오른쪽 클릭 · 주력 " + source.FocusCost;
        }

        private void OnDisable()
        {
            if (source != null) source.Landed -= OnLanded;
            if (banner != null) banner.gameObject.SetActive(false);
        }
    }
}
