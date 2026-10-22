using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    public sealed class PrototypeCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 11f, -10f);
        [SerializeField, Min(0f)] private float followSharpness = 12f;
        [SerializeField] private float lookHeight = 0.9f;

        private void Start()
        {
            if (target != null)
            {
                transform.position = target.position + offset;
                LookAtTarget();
            }
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            float blend = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(
                transform.position, target.position + offset, blend);
            LookAtTarget();
        }

        private void LookAtTarget()
        {
            Vector3 direction = target.position + Vector3.up * lookHeight
                - transform.position;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }
    }
}
