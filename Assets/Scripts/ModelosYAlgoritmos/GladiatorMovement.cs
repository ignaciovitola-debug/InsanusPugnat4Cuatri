using UnityEngine;

namespace GladiusAI
{
    public class GladiatorMovement
    {
        // Buffer compartido para el SphereCast: SphereCastAll creaba un array nuevo cada frame
        // por gladiador, basura que despues frenaba el juego cuando pasaba el GC.
        private static readonly RaycastHit[] HitBuffer = new RaycastHit[8];

        private readonly Transform self;
        private readonly Rigidbody rb;
        private readonly float moveSpeed;
        private readonly float avoidCastDistance;
        private readonly float avoidRadius;
        private readonly LayerMask obstacleLayer;
        private readonly float knockbackForce;

        // Multiplica la velocidad al caminar (1 = normal). Lo sube el bufo de la orden Atacar.
        public float SpeedMultiplier { get; set; } = 1f;

        public GladiatorMovement(Transform self, Rigidbody rb, float moveSpeed,
            float avoidCastDistance, float avoidRadius, LayerMask obstacleLayer,
            float knockbackForce)
        {
            this.self = self;
            this.rb = rb;
            this.moveSpeed = moveSpeed;
            this.avoidCastDistance = avoidCastDistance;
            this.avoidRadius = avoidRadius;
            this.obstacleLayer = obstacleLayer;
            this.knockbackForce = knockbackForce;
        }

        public void MoveToward(Vector3 targetPos, Transform ignoreObstacle = null)
        {
            Vector3 dir = targetPos - self.position;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;

            Vector3 avoid = GetAvoidanceDir(dir, ignoreObstacle);
            Vector3 finalDir = (dir + avoid * 1.5f).normalized;

            SetVelocity(finalDir);
        }

        public void Stop()
        {
            Vector3 vel = rb.linearVelocity;
            rb.linearVelocity = new Vector3(0f, vel.y, 0f);
        }

        // Ningun camino (empujon, embestida, lo que sea) puede sacar al gladiador del escenario.
        // Si la escena no tiene ArenaBounds no hace nada.
        public void KeepInsideArena()
        {
            ArenaBounds arena = ArenaBounds.Instance;
            if (arena == null) return;

            Vector3 clamped = arena.ClampPosition(rb.position, avoidRadius);
            if (clamped != rb.position)
                rb.position = clamped;
        }

        public void ApplyKnockback(Vector3 attackerPos)
        {
            Vector3 knockDir = (self.position - attackerPos).normalized;
            knockDir.y = 0f;
            rb.AddForce(knockDir * knockbackForce, ForceMode.Impulse);
        }

        // Movimiento manual (joystick): camina en esa direccion; strength 0-1 es cuanto se empujo el stick.
        public void MoveInDirection(Vector3 dir, float strength)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) { Stop(); return; }
            SetVelocity(dir.normalized * Mathf.Clamp01(strength));
        }

        private void SetVelocity(Vector3 dir)
        {
            Vector3 vel = dir * (moveSpeed * SpeedMultiplier);
            vel.y = rb.linearVelocity.y;
            rb.linearVelocity = vel;
        }

        private Vector3 GetAvoidanceDir(Vector3 desiredDir, Transform ignoreObstacle)
        {
            int hitCount = Physics.SphereCastNonAlloc(self.position, avoidRadius, desiredDir, HitBuffer, avoidCastDistance, obstacleLayer);

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = HitBuffer[i];
                // No esquivo a mi propio objetivo — a ESE justamente quiero llegar.
                if (ignoreObstacle != null &&
                    (hit.collider.transform == ignoreObstacle || hit.collider.transform.IsChildOf(ignoreObstacle)))
                    continue;

                Vector3 avoidDir = Vector3.Cross(Vector3.up, hit.normal).normalized;
                if (Vector3.Dot(avoidDir, self.right) < 0f)
                    avoidDir = -avoidDir;
                return avoidDir;
            }

            return Vector3.zero;
        }
    }
}
