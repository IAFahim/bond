using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Bond.Unity
{
    [BurstCompile(FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
    public unsafe struct BondBurstProbeJob : IJob
    {
        public NativeArray<int> Probe;

        public void Execute()
        {
            int* ptr = (int*)Probe.GetUnsafePtr();
            BondBurstProbe.Mark(ptr);
        }
    }

    [BurstCompile(FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
    public unsafe struct BondApplyStepJob : IJob
    {
        [NativeDisableUnsafePtrRestriction]
        public BondArenaRuntime* Runtime;

        public void Execute()
        {
            BondBurstProbe.Mark(&Runtime->LastApplyProbeResult);
            Runtime->StepPreApply();
        }
    }

    [BurstCompile(FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
    public unsafe struct BondStepUnitsJob : IJob
    {
        [NativeDisableUnsafePtrRestriction]
        public BondArenaRuntime* Runtime;

        public void Execute()
        {
            Runtime->StepUnits();
        }
    }

    [BurstCompile(FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
    public unsafe struct BondObserveStepJob : IJob
    {
        [NativeDisableUnsafePtrRestriction]
        public BondArenaRuntime* Runtime;

        public void Execute()
        {
            Runtime->StepPostObserve();
        }
    }

    [BurstCompile(FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
    public unsafe struct BondRewindJob : IJob
    {
        [NativeDisableUnsafePtrRestriction]
        public BondArenaRuntime* Runtime;

        public uint TargetFrame;

        [NativeDisableUnsafePtrRestriction]
        public int* Success;

        public void Execute()
        {
            *Success = Runtime->RewindTo(TargetFrame) ? 1 : 0;
        }
    }
}
