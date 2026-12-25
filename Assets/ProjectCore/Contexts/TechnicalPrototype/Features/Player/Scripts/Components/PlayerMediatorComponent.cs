using System;
using System.Collections.Generic;
using Shared;
using ProjectCore.GameCore;
using UnityEngine;
using Zenject;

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
        // The pose on screen; a hit or death pose starts before the replicated state changes.
        private PlayerEntityState _shownState;
        private ILocalCamera _localCamera;
        // Only the character of this peer's player drives the camera.
        private bool _isLocalPlayer;

        [Inject]
        private void Construct(ILocalCamera localCamera)
        {
            _localCamera = localCamera ?? throw new ArgumentNullException(nameof(localCamera));
        }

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
            _isLocalPlayer = HasSimulationAuthority && ParentNetworkBehaviour.HasInputAuthority;
        }

        protected override void OnClientRender()
        {
            Show(_animationClock.IsDeathPoseStarted ? PlayerEntityState.Dead :
                _animationClock.IsHitPoseStarted ? PlayerEntityState.Hitstun : _currentState);
            _playerAnimatorComponent.SetAttackClip(_animationClock.ActionClipIndex);
            // Clips with an explicit time are held by the clock; the animator must keep running to enter their states.
            _playerAnimatorComponent.SetPaused(_animationClock.IsHeldByReceivedHit &&
                _shownState is PlayerEntityState.Idle or PlayerEntityState.Locomotion or PlayerEntityState.Dodge);
            // Outside the combat states the last clip time is kept, so the state being blended out
            // during a transition keeps its last frame instead of flashing frame 000 (MS-04-REV-001).
            switch (_shownState)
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
            if (_isLocalPlayer) _localCamera.SetDodgeFollow(false);

            _isLocalPlayer = false;
            _handlers = null;
            _currentState = PlayerEntityState.Idle;
            _shownState = PlayerEntityState.Idle;
            if (_playerAnimatorComponent == null) return;

            _playerAnimatorComponent.SetClipTime(0f);
            _playerAnimatorComponent.SetPaused(false);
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
            // The predicted state of the local character, so the camera reacts without waiting for the host.
            if (_isLocalPlayer) _localCamera.SetDodgeFollow(_currentState == PlayerEntityState.Dodge);

            Play(_currentState);
        }

        private void Show(PlayerEntityState state)
        {
            if (_shownState != state) Play(state);
        }

        private void Play(PlayerEntityState state)
        {
            _shownState = state;
            switch (state)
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
                        nameof(state),
                        state,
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
