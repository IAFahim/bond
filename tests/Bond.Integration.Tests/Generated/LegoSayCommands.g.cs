using System;
using System.Runtime.CompilerServices;
using System.Text;
using Bond;
using Needle.Tools;

namespace Bond.Integration.Tests.Generated
{
    public enum SayWho
    {
        Me = 1,
        MyTarget = 2,
        Aimed = 3,
        LastAttacker = 4,
        Selection = 5,
        Named = 6,
        Set = 7,
    }

    public enum SayCmp { Lt = 0, Le = 1, Gt = 2, Ge = 3, Eq = 4, Ne = 5 }
    public enum SayUnit { Points = 0, Percent = 1 }
    public enum SayHold { Unset = 0, EveryTime = 1, Once = 2, While = 3, Frames = 4 }
    public enum SayShape { Added = 0, Additive = 1, Multi = 2, Cap = 3 }
    public enum SayClass { Any = 0, Unit = 1, Template = 2, Holds = 3 }

    public enum SayVerb
    {
        Hit = 0,
        Heal = 1,
        FireHit = 2,
        BoostPower = 3,
        Stun = 4,
        PlayTl = 5,
        PlaceAura = 6,
        PlayMotion = 7,
        RevokePower = 8,
        Undo = 9,
        RevokeAll = 10,
        ArmReactor = 11,
        StopTl = 12,
        StopMotion = 13,
        RemoveAura = 14,
        MoveAura = 15,
        SetAuraGain = 16,
        Launch = 17,
        Shove = 18,
        Phase = 19,
        SlowTime = 20,
        Teleport = 21,
        PauseTl = 22,
        ResumeTl = 23,
        ReverseTl = 24,
        SeekTl = 25,
    }

    public enum SayLane
    {
        MaxHealth = 0,
        Power = 1,
        MaxJumps = 2,
        RegenRate = 3,
        ThornsRate = 4,
        ConvertRate = 5,
        LifestealRate = 6,
        Strength = 7,
        RageBonus = 43,
        Health = 8,
        Kind = 9,
        Owner = 10,
        PoisonTicks = 11,
        RegenCard = 12,
        Shield = 13,
        Lifesteal = 14,
        Thorns = 15,
        ImmuneCharges = 16,
        ImmuneMask = 17,
        KindMask = 18,
        StunTicks = 19,
        Moves = 20,
        Jumps = 21,
        JumpsDone = 22,
        Cooldown = 23,
        Casts = 24,
        HitStreak = 25,
        CritCard = 26,
        Execute = 27,
        ReviveCharges = 28,
        Converter = 29,
        FireTaken = 30,
        RageStacks = 31,
        SnapPower = 32,
        HealPerHit = 33,
        OwnerOnlyHeal = 34,
        SniperWard = 35,
        Leech = 36,
        CoreTraining = 37,
        LeapsDone = 40,
        Fury = 41,
        CritRoll = 42,
    }

    public enum SayEvent
    {
        Stunned = 1216,
        Dead = 1217,
        LowHealth = 1218,
    }

    public enum SayTrigger
    {
        EventStunned = 0,
        EventDead = 1,
        EventLowHealth = 2,
        InputHitButton = 3,
        InputJumpButton = 4,
        ClipIntroClip = 5,
        ClipLoopClip = 6,
        AreaFireZone = 7,
        TouchGround = 8,
        TriggerPad = 9,
    }

    [NeedleTools]
    public partial interface IBondGeneratedCommands
    {
        [Tool("Deal physical damage")]
        void Hit([global::Needle.Arg(Inferred = true), Param("me, my_target, aimed, set, or a unit's name")] Utf8Text32 target, [Param("Magnitude")] int amount = 20);
        [Tool("Restore health")]
        void Heal([global::Needle.Arg(Inferred = true), Param("me, my_target, set, or a unit's name")] Utf8Text32 target, [Param("Magnitude")] int amount = 25);
        [Tool("Deal fire damage")]
        void FireHit([global::Needle.Arg(Inferred = true), Param("me, my_target, or a unit's name")] Utf8Text32 target, [Param("Magnitude")] int amount = 30);
        [Tool("Grant temporary power stat")]
        void BoostPower([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 10, [Param("Duration in frames (0 for permanent)")] int frames = 120, [Param("Modifier stacking shape")] SayShape shape = SayShape.Added);
        [Tool("Apply stun ticks")]
        void Stun([global::Needle.Arg(Inferred = true), Param("my_target, or a unit's name")] Utf8Text32 target, [Param("Magnitude")] int ticks = 5);
        [Tool("Play a tl timeline to its end")]
        void PlayTl([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 1, [Param("Duration in frames (0 for permanent)")] int frames = 0);
        [Tool("Place a Gi influence stamp")]
        void PlaceAura([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 0, [Param("Grid/world X coordinate")] int x = 0, [Param("Grid/world Y coordinate")] int y = 0);
        [Tool("Play an SA.Animation clip")]
        void PlayMotion([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 0, [Param("Duration in frames (0 for permanent)")] int frames = 0);
        [Tool("Revoke power buffs")]
        void RevokePower([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget);
        [Tool("Undo last command")]
        void Undo();
        [Tool("Revoke all grants")]
        void RevokeAll();
        [Tool("Stop a tl timeline")]
        void StopTl([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 1);
        [Tool("Stop an SA.Animation clip")]
        void StopMotion([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 0);
        [Tool("Remove a placed Gi aura")]
        void RemoveAura([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 0);
        [Tool("Move a placed Gi aura")]
        void MoveAura([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 0, [Param("Grid/world X coordinate")] int x = 0, [Param("Grid/world Y coordinate")] int y = 0);
        [Tool("Change a placed Gi aura's strength")]
        void SetAuraGain([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 25);
        [Tool("Push a unit up with a py impulse, in thousandths of a newton-second")]
        void Launch([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int impulse = 5000);
        [Tool("Push a unit along x with a py impulse, in thousandths of a newton-second")]
        void Shove([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int impulse = 3000);
        [Tool("Let a unit pass through every py body for a while")]
        void Phase([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 0, [Param("Duration in frames (0 for permanent)")] int frames = 60);
        [Tool("Run py physics at this many thousandths of normal speed for a while")]
        void SlowTime([Param("Magnitude")] int permille = 500, [Param("Duration in frames (0 for permanent)")] int frames = 120);
        [Tool("Move a unit to a py teleport anchor and stop it")]
        void Teleport([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int anchor = 0);
        [Tool("Hold a tl timeline where it is, for a while or until resume_tl")]
        void PauseTl([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 1, [Param("Duration in frames (0 for permanent)")] int frames = 0);
        [Tool("Let a held tl timeline play on")]
        void ResumeTl([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 1);
        [Tool("Play a tl timeline backwards from where it is, for a while or for good")]
        void ReverseTl([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 1, [Param("Duration in frames (0 for permanent)")] int frames = 0);
        [Tool("Jump a tl timeline to a frame and carry on from there")]
        void SeekTl([global::Needle.Arg(Inferred = true), Param("Who this targets")] SayWho who = SayWho.MyTarget, [Param("Magnitude")] int amount = 1, [Param("Frame")] int frame = 0);
    }

    [NeedleTools]
    public partial interface IBondGeneratedRuleCommands
    {
        [Tool("Start a rule with the event, input, clip, or area trigger.")]
        void RuleWhen([Param("Trigger source")] SayTrigger trigger, [Param("Fire when ending instead of starting")] bool ends = false);
        [Tool("Add a numeric stat or intrinsic condition to the rule.")]
        void RuleIfValue([Param("Stat or intrinsic")] SayLane stat, [Param("Comparison operator")] SayCmp op, [Param("Value or percentage")] int value, [Param("Points or percent")] SayUnit unit = SayUnit.Points, [Param("Denominator stat when percent")] SayLane ofStat = (SayLane)0);
        [Tool("Add an event or flag presence condition to the rule.")]
        void RuleIfHas([Param("Event or flag")] SayEvent ev, [Param("True if active, false if absent")] bool active = true);
        [Tool("Set the effect verb the rule fires.")]
        void RuleThen([Param("Verb to fire")] SayVerb verb, [Param("Amount")] int amount = 0, [Param("Duration in frames")] int frames = 0, [Param("Target self instead of trigger subject")] bool onSelf = true);
        [Tool("Specify who the rule applies to.")]
        void RuleFor([Param("Scope class")] SayClass cls = SayClass.Any, [Param("Optional template or lane id")] int arg = 0);
        [Tool("Specify how long the rule effect holds.")]
        void RuleHold([Param("Hold mode")] SayHold hold = SayHold.Unset, [Param("Frames when Hold is Frames")] int frames = 0);
        [Tool("Undo the last clause of the current rule draft.")]
        void RuleUndo();
        [Tool("Build and check the completed rule draft.")]
        void RuleDone();
        [Tool("Confirm a pending rule or high-risk command.")]
        void RuleConfirm();
        [Tool("Cancel the pending rule or command.")]
        void RuleCancel();
    }

    public unsafe struct BondSaySink : IBondGeneratedCommands, IBondGeneratedRuleCommands
    {
        public BondLoop Bond;
        public BondTables* Tables;
        public BondContext Context;
        public ushort Issuer;
        public ushort ConfidenceBp;
        public uint Now;
        public RuleDraft Draft;
        public RuleReason LastRuleReason;
        public RuleSet BuiltRule;
        public int LastChain;
        public AdmitResult LastResult;
        public BondCommand LastCommand;
        public byte* Sentence;
        public int SentenceLength;
        public TargetFix LastFix;

        public AdmitResult Admit(BondCommand cmd)
        {
            LastCommand = cmd;
            LastResult = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);
            return LastResult;
        }

        public void Hit(Utf8Text32 target, int amount = 20)
        {
            BondCommand cmd = default;
            cmd.Verb = 0;
            cmd.Who = WhoOf(target.Span, 0x8Eu);
            if (cmd.Who == Who.Named && target.Length > 0)
                cmd.NameHash = Hash64.Name(target.Span);
            else if (cmd.Who == Who.Named)
                cmd.Who = Who.None;
            LastFix = Sentence == null ? TargetFix.Kept : SpokenTargets.Fix(new ReadOnlySpan<byte>(Sentence, SentenceLength), ref cmd, Bond.Names, 0xCEu);
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void Heal(Utf8Text32 target, int amount = 25)
        {
            BondCommand cmd = default;
            cmd.Verb = 1;
            cmd.Who = WhoOf(target.Span, 0x86u);
            if (cmd.Who == Who.Named && target.Length > 0)
                cmd.NameHash = Hash64.Name(target.Span);
            else if (cmd.Who == Who.Named)
                cmd.Who = Who.None;
            LastFix = Sentence == null ? TargetFix.Kept : SpokenTargets.Fix(new ReadOnlySpan<byte>(Sentence, SentenceLength), ref cmd, Bond.Names, 0xC6u);
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void FireHit(Utf8Text32 target, int amount = 30)
        {
            BondCommand cmd = default;
            cmd.Verb = 2;
            cmd.Who = WhoOf(target.Span, 0x6u);
            if (cmd.Who == Who.Named && target.Length > 0)
                cmd.NameHash = Hash64.Name(target.Span);
            else if (cmd.Who == Who.Named)
                cmd.Who = Who.None;
            LastFix = Sentence == null ? TargetFix.Kept : SpokenTargets.Fix(new ReadOnlySpan<byte>(Sentence, SentenceLength), ref cmd, Bond.Names, 0x46u);
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void BoostPower(SayWho who = SayWho.MyTarget, int amount = 10, int frames = 120, SayShape shape = SayShape.Added)
        {
            BondCommand cmd = default;
            cmd.Verb = 3;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            cmd.Frames = frames;
            cmd.Presence |= Has.Frames;
            cmd.Arg0 = (uint)shape;
            cmd.Presence |= Has.Arg0;
            Admit(cmd);
        }

        public void Stun(Utf8Text32 target, int ticks = 5)
        {
            BondCommand cmd = default;
            cmd.Verb = 4;
            cmd.Who = WhoOf(target.Span, 0x4u);
            if (cmd.Who == Who.Named && target.Length > 0)
                cmd.NameHash = Hash64.Name(target.Span);
            else if (cmd.Who == Who.Named)
                cmd.Who = Who.None;
            LastFix = Sentence == null ? TargetFix.Kept : SpokenTargets.Fix(new ReadOnlySpan<byte>(Sentence, SentenceLength), ref cmd, Bond.Names, 0x44u);
            cmd.Amount = ticks;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void PlayTl(SayWho who = SayWho.MyTarget, int amount = 1, int frames = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 5;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            cmd.Frames = frames;
            cmd.Presence |= Has.Frames;
            Admit(cmd);
        }

        public void PlaceAura(SayWho who = SayWho.MyTarget, int amount = 0, int x = 0, int y = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 6;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Context.NoPlace = x == 0 && y == 0 ? (byte)1 : (byte)0;
            Context.PlaceX = x;
            Context.PlaceY = y;
            cmd.Arg0 = unchecked((uint)x);
            cmd.Arg1 = unchecked((uint)y);
            cmd.Presence |= Has.Arg0 | Has.Arg1;
            Admit(cmd);
        }

        public void PlayMotion(SayWho who = SayWho.MyTarget, int amount = 0, int frames = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 7;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            cmd.Frames = frames;
            cmd.Presence |= Has.Frames;
            Admit(cmd);
        }

        public void RevokePower(SayWho who = SayWho.MyTarget)
        {
            BondCommand cmd = default;
            cmd.Verb = 8;
            cmd.Who = (Who)who;
            Admit(cmd);
        }

        public void Undo()
        {
            BondCommand cmd = default;
            cmd.Verb = 9;
            cmd.Who = Who.None;
            Admit(cmd);
        }

        public void RevokeAll()
        {
            BondCommand cmd = default;
            cmd.Verb = 10;
            cmd.Who = Who.None;
            Admit(cmd);
        }

        public void StopTl(SayWho who = SayWho.MyTarget, int amount = 1)
        {
            BondCommand cmd = default;
            cmd.Verb = 12;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void StopMotion(SayWho who = SayWho.MyTarget, int amount = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 13;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void RemoveAura(SayWho who = SayWho.MyTarget, int amount = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 14;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void MoveAura(SayWho who = SayWho.MyTarget, int amount = 0, int x = 0, int y = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 15;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Context.NoPlace = x == 0 && y == 0 ? (byte)1 : (byte)0;
            Context.PlaceX = x;
            Context.PlaceY = y;
            cmd.Arg0 = unchecked((uint)x);
            cmd.Arg1 = unchecked((uint)y);
            cmd.Presence |= Has.Arg0 | Has.Arg1;
            Admit(cmd);
        }

        public void SetAuraGain(SayWho who = SayWho.MyTarget, int amount = 25)
        {
            BondCommand cmd = default;
            cmd.Verb = 16;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void Launch(SayWho who = SayWho.MyTarget, int impulse = 5000)
        {
            BondCommand cmd = default;
            cmd.Verb = 17;
            cmd.Who = (Who)who;
            cmd.Amount = impulse;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void Shove(SayWho who = SayWho.MyTarget, int impulse = 3000)
        {
            BondCommand cmd = default;
            cmd.Verb = 18;
            cmd.Who = (Who)who;
            cmd.Amount = impulse;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void Phase(SayWho who = SayWho.MyTarget, int amount = 0, int frames = 60)
        {
            BondCommand cmd = default;
            cmd.Verb = 19;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            cmd.Frames = frames;
            cmd.Presence |= Has.Frames;
            Admit(cmd);
        }

        public void SlowTime(int permille = 500, int frames = 120)
        {
            BondCommand cmd = default;
            cmd.Verb = 20;
            cmd.Who = Who.None;
            cmd.Amount = permille;
            cmd.Presence |= Has.Amount;
            cmd.Frames = frames;
            cmd.Presence |= Has.Frames;
            Admit(cmd);
        }

        public void Teleport(SayWho who = SayWho.MyTarget, int anchor = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 21;
            cmd.Who = (Who)who;
            cmd.Amount = anchor;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void PauseTl(SayWho who = SayWho.MyTarget, int amount = 1, int frames = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 22;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            cmd.Frames = frames;
            cmd.Presence |= Has.Frames;
            Admit(cmd);
        }

        public void ResumeTl(SayWho who = SayWho.MyTarget, int amount = 1)
        {
            BondCommand cmd = default;
            cmd.Verb = 23;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            Admit(cmd);
        }

        public void ReverseTl(SayWho who = SayWho.MyTarget, int amount = 1, int frames = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 24;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            cmd.Frames = frames;
            cmd.Presence |= Has.Frames;
            Admit(cmd);
        }

        public void SeekTl(SayWho who = SayWho.MyTarget, int amount = 1, int frame = 0)
        {
            BondCommand cmd = default;
            cmd.Verb = 25;
            cmd.Who = (Who)who;
            cmd.Amount = amount;
            cmd.Presence |= Has.Amount;
            cmd.Arg0 = unchecked((uint)frame);
            cmd.Presence |= Has.Arg0;
            Admit(cmd);
        }

        public void RuleWhen(SayTrigger trigger, bool ends = false)
        {
            EdgeKind kind;
            ushort id;
            switch ((int)trigger)
            {
                case 0: kind = ends ? EdgeKind.EventLeave : EdgeKind.EventEnter; id = 1216; break;
                case 1: kind = ends ? EdgeKind.EventLeave : EdgeKind.EventEnter; id = 1217; break;
                case 2: kind = ends ? EdgeKind.EventLeave : EdgeKind.EventEnter; id = 1218; break;
                case 3: kind = ends ? EdgeKind.Input : EdgeKind.Input; id = 0; break;
                case 4: kind = ends ? EdgeKind.Input : EdgeKind.Input; id = 1; break;
                case 5: kind = ends ? EdgeKind.ClipEnd : EdgeKind.ClipStart; id = 1; break;
                case 6: kind = ends ? EdgeKind.ClipEnd : EdgeKind.ClipStart; id = 2; break;
                case 7: kind = ends ? EdgeKind.AreaLeave : EdgeKind.AreaEnter; id = 0; break;
                case 8: kind = ends ? EdgeKind.ContactLeave : EdgeKind.ContactEnter; id = 0; break;
                case 9: kind = ends ? EdgeKind.TriggerLeave : EdgeKind.TriggerEnter; id = 0; break;
                default: LastRuleReason = RuleReason.BadTrigger; return;
            }
            LastRuleReason = Draft.When(kind, id);
        }

        public void RuleIfValue(SayLane stat, SayCmp op, int value, SayUnit unit = SayUnit.Points, SayLane ofStat = (SayLane)0)
        {
            if (unit == SayUnit.Percent)
                LastRuleReason = Draft.IfPercent((ushort)stat, (Cmp)op, value, (ushort)ofStat);
            else
                LastRuleReason = Draft.IfValue((ushort)stat, (Cmp)op, value);
        }

        public void RuleIfHas(SayEvent ev, bool active = true)
        {
            LastRuleReason = Draft.IfLevel((ushort)ev, active);
        }

        public void RuleThen(SayVerb verb, int amount = 0, int frames = 0, bool onSelf = true)
        {
            LastRuleReason = Draft.Then((ushort)verb, amount, frames, onSelf ? EffectTo.Self : EffectTo.Other, 0u);
        }

        public void RuleFor(SayClass cls = SayClass.Any, int arg = 0)
        {
            LastRuleReason = Draft.For((ClassKind)cls, (uint)arg);
        }

        public void RuleHold(SayHold hold = SayHold.Unset, int frames = 0)
        {
            LastRuleReason = Draft.HoldAs((Hold)hold, frames);
        }

        public void RuleUndo()
        {
            LastRuleReason = Draft.UndoLast();
        }

        public void RuleDone()
        {
            if (Tables == null) { LastRuleReason = RuleReason.BadEffect; LastChain = -1; return; }
            LastRuleReason = Draft.Build(ref *Tables, out BuiltRule);
            if (LastRuleReason != RuleReason.None) { LastChain = -1; return; }
            LastChain = Bond.ChainWith(ref BuiltRule.On);
        }

        public void RuleConfirm()
        {
            if (BuiltRule.Count > 0)
            {
                LastResult = ArmReactorDef(ref BuiltRule.On);
                Draft.Clear();
                BuiltRule = default;
                return;
            }
            LastResult = Bond.Confirm(Issuer, Now);
        }

        public void RuleCancel()
        {
            Bond.CancelPending(Issuer);
            Draft.Clear();
            BuiltRule = default;
        }

        AdmitResult ArmReactorDef(ref ReactorDef def)
        {
            ushort armVerb = FindArmReactorVerb();
            if (armVerb == ushort.MaxValue)
                return new AdmitResult { Verdict = Verdict.Rejected, Reason = Reason.BadArgument };
            int id = Bond.FindReactor(ref def);
            bool fresh = id < 0;
            if (fresh) id = Bond.DefineReactor(ref def);
            if (id < 0)
                return new AdmitResult { Verdict = Verdict.Rejected, Reason = Reason.BadArgument };
            BondCommand cmd = default;
            cmd.Verb = armVerb;
            cmd.Who = Who.None;
            cmd.Presence = Has.Arg0;
            cmd.Arg0 = (uint)id;
            AdmitResult admit = Bond.Admit(ref cmd, ref Context, Issuer, ConfidenceBp, Now);
            if (fresh && admit.Verdict == Verdict.Rejected) Bond.UndefineReactor(id);
            return admit;
        }

        ushort FindArmReactorVerb()
        {
            if (Tables == null) return ushort.MaxValue;
            for (int i = 0; i < Tables->VerbCount; i++)
                if (Tables->Verbs[i].Recipe == Recipe.ArmReactor) return (ushort)i;
            return ushort.MaxValue;
        }

        public static Who WhoOf(ReadOnlySpan<byte> text, uint allowed)
        {
            if ((allowed & (1u << (int)Who.Me)) != 0 && Keyword(text, KwMe)) return Who.Me;
            if ((allowed & (1u << (int)Who.MyTarget)) != 0 && Keyword(text, KwMyTarget)) return Who.MyTarget;
            if ((allowed & (1u << (int)Who.Aimed)) != 0 && Keyword(text, KwAimed)) return Who.Aimed;
            if ((allowed & (1u << (int)Who.LastAttacker)) != 0 && Keyword(text, KwLastAttacker)) return Who.LastAttacker;
            if ((allowed & (1u << (int)Who.Selection)) != 0 && Keyword(text, KwSelection)) return Who.Selection;
            if ((allowed & (1u << (int)Who.Set)) != 0 && Keyword(text, KwSet)) return Who.Set;
            return Who.Named;
        }

        static ReadOnlySpan<byte> KwMe => new byte[] { (byte)'m', (byte)'e' };
        static ReadOnlySpan<byte> KwMyTarget => new byte[] { (byte)'m', (byte)'y', (byte)'_', (byte)'t', (byte)'a', (byte)'r', (byte)'g', (byte)'e', (byte)'t' };
        static ReadOnlySpan<byte> KwAimed => new byte[] { (byte)'a', (byte)'i', (byte)'m', (byte)'e', (byte)'d' };
        static ReadOnlySpan<byte> KwLastAttacker => new byte[] { (byte)'l', (byte)'a', (byte)'s', (byte)'t', (byte)'_', (byte)'a', (byte)'t', (byte)'t', (byte)'a', (byte)'c', (byte)'k', (byte)'e', (byte)'r' };
        static ReadOnlySpan<byte> KwSelection => new byte[] { (byte)'s', (byte)'e', (byte)'l', (byte)'e', (byte)'c', (byte)'t', (byte)'i', (byte)'o', (byte)'n' };
        static ReadOnlySpan<byte> KwSet => new byte[] { (byte)'s', (byte)'e', (byte)'t' };

        static bool Keyword(ReadOnlySpan<byte> text, ReadOnlySpan<byte> word)
        {
            if (text.Length != word.Length) return false;
            for (int i = 0; i < text.Length; i++)
            {
                byte c = text[i];
                if (c == (byte)' ') c = (byte)'_';
                else if (c >= (byte)'A' && c <= (byte)'Z') c = (byte)(c + 32);
                if (c != word[i]) return false;
            }
            return true;
        }
    }
}
