using System;
using System.Collections.Generic;
using Shared;
using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerMediatorComponent : BaseNetworkEntityComponent, IPlayerMediator
    {
        [Header("COLLEAGUES")]
        [SerializeField] private PlayerAnimatorComponent _playerAnimatorComponent;
        [SerializeField] private CombatAnimationClockComponent _animationClock;

        private List<Action<HandlerPayload>> _handlers;
        // Local presentation copy of the replicated state, taken from the state change payload.
        private PlayerEntityState _currentState;

        protected override void OnInitialize()
        {
            if (_playerAnimatorComponent == null || _animationClock == null)
            {
                throw new InvalidOperationException("Player mediator requires the player animator component and the animation clock.");
            }

            _handlers = new List<Action<HandlerPayload>>
            {
                HandleEntityStateChanged,
                HandleFacingDirectionChanged,
            };
        }

        protected override void OnClientRender()
        {
            _playerAnimatorComponent.SetAttackClip(_animationClock.ActionClipIndex);
            // Outside the combat states the last clip time is kept, so the state being blended out
            // during a transition keeps its last frame instead of flashing frame 000 (MS-04-REV-001).
            switch (_currentState)
            {
                case PlayerEntityState.Attack:
                    _playerAnimatorComponent.SetClipTime(_animationClock.ActionTime);
                    break;

                case PlayerEntityState.Hitstun:
                    _playerAnimatorComponent.SetClipTime(_animationClock.HitTime);
                    break;

                case PlayerEntityState.Dead:
                    _playerAnimatorComponent.SetClipTime(_animationClock.DeathTime);
                    break;
            }
        }

        protected override void OnResetLocalRuntime()
        {
            _handlers = null;
            _currentState = PlayerEntityState.Idle;
            if (_playerAnimatorComponent != null) _playerAnimatorComponent.SetClipTime(0f);
        }

        public void Notify(HandlerPayload payload)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (!IsComponentAvailable)
            {
                return;
            }

            foreach (Action<HandlerPayload> handler in _handlers)
            {
                handler.Invoke(payload);
            }
        }

        private void HandleEntityStateChanged(HandlerPayload payload)
        {
            if (payload is not PlayerEntityStateChangedPayload entityStateChangedPayload)
            {
                return;
            }

            _currentState = entityStateChangedPayload.CurrentEntityState;
            switch (_currentState)
            {
                case PlayerEntityState.Idle:
                    _playerAnimatorComponent.PlayIdle();
                    break;

                case PlayerEntityState.Attack:
                    _playerAnimatorComponent.PlayAttack();
                    break;

                case PlayerEntityState.Hitstun:
                    _playerAnimatorComponent.PlayHit();
                    break;

                case PlayerEntityState.Dead:
                    _playerAnimatorComponent.PlayDeath();
                    break;

                case PlayerEntityState.Locomotion:
                    _playerAnimatorComponent.PlayLocomotion();
                    break;

                case PlayerEntityState.Dodge:
                    _playerAnimatorComponent.PlayDodge();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(entityStateChangedPayload.CurrentEntityState),
                        entityStateChangedPayload.CurrentEntityState,
                        "Player entity state does not have a presentation handler.");
            }
        }

        private void HandleFacingDirectionChanged(HandlerPayload payload)
        {
            if (payload is PlayerFacingDirectionChangedPayload facingDirectionChangedPayload)
            {
                _playerAnimatorComponent.SetFacingDirection(facingDirectionChangedPayload.FacingDirection);
            }
        }
    }
}
