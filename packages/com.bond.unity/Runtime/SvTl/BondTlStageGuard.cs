using Unity.Entities;

namespace Bond.Unity.Sv.Tl
{
    [DisableAutoCreation]
    sealed partial class BondTlStageGuard : SystemBase
    {
        internal BondTlStage Stage;

        protected override void OnUpdate()
        {
        }

        protected override void OnDestroy()
        {
            BondTlStage stage = Stage;
            Stage = null;
            stage?.WorldCloses();
        }
    }
}
