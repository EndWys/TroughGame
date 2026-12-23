using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerAnimatorComponent : MonoBehaviour
    {
        private static readonly int MovementStateParameter = Animator.StringToHash("MovementState");
        private static readonly int DirectionXParameter = Animator.StringToHash("DirectionX");
        private static readonly int DirectionYParameter = Animator.StringToHash("DirectionY");
        private static readonly int AttackClipParameter = Animator.StringToHash("AttackClip");
        private static readonly int ActionTimeParameter = Animator.StringToHash("ActionTime");

        [SerializeField] private Animator _animator;

        /// <summary>Animator state selector as last written: the <see cref="PlayerEntityState"/> value.</summary>
        public PlayerEntityState CurrentAnimationState => (PlayerEntityState)_animator.GetInteger(MovementStateParameter);

        public int AttackClip => _animator.GetInteger(AttackClipParameter);

        public float ClipTime => _animator.GetFloat(ActionTimeParameter);

        public void PlayIdle()
        {
            _animator.SetInteger(MovementStateParameter, (int)PlayerEntityState.Idle);
        }

        public void PlayLocomotion()
        {
            _animator.SetInteger(MovementStateParameter, (int)PlayerEntityState.Locomotion);
        }

        public void PlayDodge()
        {
            _animator.SetInteger(MovementStateParameter, (int)PlayerEntityState.Dodge);
        }

        public void PlayAttack()
        {
            _animator.SetInteger(MovementStateParameter, (int)PlayerEntityState.Attack);
        }

        public void PlayHit()
        {
            _animator.SetInteger(MovementStateParameter, (int)PlayerEntityState.Hitstun);
        }

        public void PlayDeath()
        {
            _animator.SetInteger(MovementStateParameter, (int)PlayerEntityState.Dead);
        }

        /// <summary>Selects the attack clip (1 sword, 2 spin, 3 ice); 0 when no action runs.</summary>
        public void SetAttackClip(int attackClip)
        {
            _animator.SetInteger(AttackClipParameter, attackClip);
        }

        /// <summary>Normalized time of the current action, hit or death clip; the states use it as Motion Time.</summary>
        public void SetClipTime(float normalizedTime)
        {
            _animator.SetFloat(ActionTimeParameter, normalizedTime);
        }

        /// <summary>Freezes or resumes the clips that run on animator time.</summary>
        public void SetPaused(bool isPaused)
        {
            _animator.speed = isPaused ? 0f : 1f;
        }

        public void SetFacingDirection(PlayerFacingDirection facingDirection)
        {
            Vector2 direction = PlayerFacingDirectionUtility.ToVector(facingDirection);
            _animator.SetFloat(DirectionXParameter, direction.x);
            _animator.SetFloat(DirectionYParameter, direction.y);
        }
    }
}
