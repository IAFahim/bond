using System.Collections.Generic;
using Bond.Unity.Sv.SaScene;
using NUnit.Framework;
using SA;
using Unity.Collections;
using Unity.Entities;

namespace Bond.Unity.Sv.Sa.Tests.EditMode
{
    public sealed class BondSaSceneTests
    {
        const float SecondsPerFrame = 1f / 60f;
        const int CharacterUnit = 1;
        static readonly int[] UnitSlots = { 0, 64, 128 };
        static readonly float[] ClipSeconds = { 2f, 0.5f, 4f };

        World world;
        Entity character;
        BlobAssetReference<RigBlob> skeleton;
        readonly List<BlobAssetReference<Clip>> clipBlobs = new List<BlobAssetReference<Clip>>();
        readonly List<string> notes = new List<string>();
        readonly List<Edge> edges = new List<Edge>();
        BondSvSaBridge standIn;
        BondSvSaSceneBridge scene;
        SystemHandle shownSystem;
        uint frame;

        uint CharacterSlot => (uint)UnitSlots[CharacterUnit];

        [SetUp]
        public void MakeACharacterThatIsUnitOne()
        {
            world = new World("bond-sa-scene-test");
            EntityManager manager = world.EntityManager;
            character = manager.CreateEntity();
            manager.AddComponentData(character, new BondUnit { Index = CharacterUnit });

            using (var rigBuilder = new BlobBuilder(Allocator.Temp))
            {
                ref RigBlob rig = ref rigBuilder.ConstructRoot<RigBlob>();
                BlobBuilderArray<Bone> bones = rigBuilder.Allocate(ref rig.Bones, 1);
                bones[0] = new Bone { Parent = -1 };
                skeleton = rigBuilder.CreateBlobAssetReference<RigBlob>(Allocator.Persistent);
            }
            manager.AddComponentData(character, new Rig { Value = skeleton });
            manager.AddComponentData(character, new TimeScale { Value = 1f });
            foreach (float seconds in ClipSeconds)
            {
                using var clipBuilder = new BlobBuilder(Allocator.Temp);
                ref Clip clip = ref clipBuilder.ConstructRoot<Clip>();
                clip.Duration = seconds;
                clipBlobs.Add(clipBuilder.CreateBlobAssetReference<Clip>(Allocator.Persistent));
            }
            DynamicBuffer<ClipAsset> clipAssets = manager.AddBuffer<ClipAsset>(character);
            foreach (BlobAssetReference<Clip> blob in clipBlobs) clipAssets.Add(new ClipAsset { Value = blob });
            manager.AddBuffer<ClipState>(character);

            standIn = (BondSvSaBridge)BondSvSaBridge.Create(UnitSlots, 120);
            scene = (BondSvSaSceneBridge)BondSvSaSceneBridge.CreateForScene(world, UnitSlots, 120, new List<IBondHostBridge> { standIn }, notes.Add);
            shownSystem = world.CreateSystem<BondSaClipsShownSystem>();
            frame = 0;
        }

        [TearDown]
        public void RemoveTheCharacter()
        {
            scene?.Dispose();
            world.Dispose();
            foreach (BlobAssetReference<Clip> blob in clipBlobs) blob.Dispose();
            clipBlobs.Clear();
            skeleton.Dispose();
            notes.Clear();
        }

        void Say(byte port, ushort clip)
        {
            var op = new BondOp { Kind = (OpKind)port, A = clip };
            standIn.Handle(ref op, CharacterSlot);
            scene.Handle(ref op, CharacterSlot);
        }

        void StepFrames(int frames, System.Action sayOnTheFirstFrame = null)
        {
            for (int i = 0; i < frames; i++)
            {
                standIn.CaptureSnapshot(frame);
                scene.CaptureSnapshot(frame);
                if (i == 0) sayOnTheFirstFrame?.Invoke();
                standIn.Step(frame, SecondsPerFrame, edges);
                scene.Step(frame, SecondsPerFrame, edges);
                frame++;
            }
        }

        DynamicBuffer<ClipState> ClipsTheRigShows()
        {
            shownSystem.Update(world.Unmanaged);
            world.EntityManager.CompleteAllTrackedJobs();
            return world.EntityManager.GetBuffer<ClipState>(character, true);
        }

        [Test]
        public void PlayMotionUsesTheLengthOfTheCharactersOwnClip()
        {
            StepFrames(15, () => Say(BondPorts.SaPlayClip, 1));

            Assert.That(scene.ClipsOf(CharacterUnit).IsPlaying(0, 1), Is.True);
            Assert.That(scene.ClipsOf(CharacterUnit).NormalizedTime(0, 1), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(standIn.State.IsPlaying((int)CharacterSlot, 1), Is.False, "the stand-in leaves a unit with a character alone");
        }

        [Test]
        public void TheRigShowsWhatBondPlays()
        {
            StepFrames(15, () => Say(BondPorts.SaPlayClip, 2));

            DynamicBuffer<ClipState> shown = ClipsTheRigShows();
            Assert.That(shown.Length, Is.EqualTo(1));
            Assert.That(shown[0].Clip.Index, Is.EqualTo(2));
            Assert.That(shown[0].Phase, Is.EqualTo(scene.ClipsOf(CharacterUnit).StatesOf(0)[0].Phase));
            Assert.That(shown[0].Phase, Is.EqualTo(15f / 60f / 4f).Within(1e-4f));
        }

        [Test]
        public void ClipEdgesNameTheUnitsSlotAndTheMotionRange()
        {
            StepFrames(2, () => Say(BondPorts.SaPlayClip, 1));

            Assert.That(edges.Exists(e => e.Kind == EdgeKind.ClipStart && e.Slot == CharacterSlot && e.Id == BondPorts.SaClipEdge(1)), Is.True);
            Assert.That(edges.TrueForAll(e => e.Slot == CharacterSlot), Is.True);
        }

        [Test]
        public void GoingBackShowsTheSamePoseExactly()
        {
            StepFrames(10, () => Say(BondPorts.SaPlayClip, 0));
            uint back = frame;
            StepFrames(1);
            float phaseThen = ClipsTheRigShows()[0].Phase;
            StepFrames(20, () => Say(BondPorts.SaTransition, 2));

            Assert.That(scene.CanRestore(back), Is.True);
            Assert.That(scene.RestoreSnapshot(back), Is.True);
            frame = back;
            StepFrames(1);

            DynamicBuffer<ClipState> shown = ClipsTheRigShows();
            Assert.That(shown.Length, Is.EqualTo(1));
            Assert.That(shown[0].Clip.Index, Is.EqualTo(0));
            Assert.That(shown[0].Phase, Is.EqualTo(phaseThen));
        }

        [Test]
        public void AMotionTheCharacterDoesNotHaveIsRefusedOnceInTheTrace()
        {
            StepFrames(2, () =>
            {
                Say(BondPorts.SaPlayClip, 7);
                Say(BondPorts.SaPlayClip, 7);
            });

            Assert.That(scene.ClipsOf(CharacterUnit).CountOf(0), Is.EqualTo(0));
            Assert.That(notes.FindAll(n => n.Contains("no motion 7")).Count, Is.EqualTo(1));
        }

        [Test]
        public void EndingThePlaygroundGivesTheRigBackItsOwnClips()
        {
            EntityManager manager = world.EntityManager;
            StepFrames(5, () => Say(BondPorts.SaPlayClip, 1));
            ClipsTheRigShows();

            scene.Dispose();
            scene = null;

            Assert.That(manager.HasBuffer<BondSaClip>(character), Is.False);
            Assert.That(manager.GetBuffer<ClipState>(character, true).Length, Is.EqualTo(0));
        }
    }
}
