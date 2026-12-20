using ProjectCore.GameCore;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyInputSourceComponent : BaseEntityInputSourceComponent<EnemyInputFrameData>
    {
        private EnemyInputFrameData _currentInput;
        private bool _hasInput;

        public override bool TryGetInput(out EnemyInputFrameData input)
        {
            input = _currentInput;
            return _hasInput;
        }

        public void SetInput(EnemyInputData input)
        {
            _currentInput = new EnemyInputFrameData(
                direction: input.Direction,
                isDashRequested: input.IsDashRequested,
                dashTargetPosition: input.DashTargetPosition,
                isAttackRequested: input.IsAttackRequested);
            _hasInput = true;
        }

        public void ClearInput()
        {
            _currentInput = default;
            _hasInput = false;
        }

        protected override void OnInitialize()
        {
            ClearInput();
        }
    }
}
