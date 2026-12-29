#nullable enable
namespace Bond.Lego
{
    public enum BondGeneratedRuleCommandKind : byte
    {
        None = 0,
        RuleWhen = 1,
        RuleIfValue = 2,
        RuleIfHas = 3,
        RuleThen = 4,
        RuleFor = 5,
        RuleHold = 6,
        RuleUndo = 7,
        RuleDone = 8,
        RuleConfirm = 9,
        RuleCancel = 10,
    }

    public struct RuleWhenArgs
    {
        public global::Bond.Lego.SayTrigger Trigger;
        public bool Ends;
    }

    public struct RuleIfValueArgs
    {
        public global::Bond.Lego.SayLane Stat;
        public global::Bond.Lego.SayCmp Op;
        public int Value;
        public global::Bond.Lego.SayUnit Unit;
        public global::Bond.Lego.SayLane OfStat;
    }

    public struct RuleIfHasArgs
    {
        public global::Bond.Lego.SayEvent Ev;
        public bool Active;
    }

    public struct RuleThenArgs
    {
        public global::Bond.Lego.SayVerb Verb;
        public int Amount;
        public int Frames;
        public bool OnSelf;
    }

    public struct RuleForArgs
    {
        public global::Bond.Lego.SayClass Cls;
        public int Arg;
    }

    public struct RuleHoldArgs
    {
        public global::Bond.Lego.SayHold Hold;
        public int Frames;
    }

    public struct RuleUndoArgs
    {
    }

    public struct RuleDoneArgs
    {
    }

    public struct RuleConfirmArgs
    {
    }

    public struct RuleCancelArgs
    {
    }

    public struct BondGeneratedRuleCommand
    {
        public BondGeneratedRuleCommandKind Kind;
        public uint Presence;
        public RuleWhenArgs RuleWhen;
        public RuleIfValueArgs RuleIfValue;
        public RuleIfHasArgs RuleIfHas;
        public RuleThenArgs RuleThen;
        public RuleForArgs RuleFor;
        public RuleHoldArgs RuleHold;
        public RuleUndoArgs RuleUndo;
        public RuleDoneArgs RuleDone;
        public RuleConfirmArgs RuleConfirm;
        public RuleCancelArgs RuleCancel;
    }

    public struct BondGeneratedRuleSink : global::Needle.Tools.ICallSink<BondGeneratedRuleCommand>
    {
        public BondGeneratedRuleCommand Command;
        public int CallCount { get; private set; }
        int _tool;
        int _property;
        global::Needle.Tools.Utf8Text64 _number;
        bool _numberOverflow;
        int _scalar;
        bool _ready;

        public bool TryTakeCall(out BondGeneratedRuleCommand command)
        {
            if (!_ready) { command = default; return false; }
            _ready = false;
            command = Command;
            return true;
        }

        public void ToolSelected(int tool)
        {
            Command = default;
            _tool = tool;
            _property = -1;
            _number.Length = 0;
            _numberOverflow = false;
            _scalar = 0;
            _ready = false;
            if ((uint)tool < 10u)
                Command.Kind = (BondGeneratedRuleCommandKind)(tool + 1);
        }

        public void PropertySelected(int property)
        {
            _property = property;
            _number.Length = 0;
            _numberOverflow = false;
            _scalar = 0;
        }

        public void StringByte(byte value)
        {
        }

        public void NumberByte(byte value)
        {
            if (_number.Length < global::Needle.Tools.Utf8Text64.Capacity) _number.Buffer[_number.Length++] = value;
            else _numberOverflow = true;
        }

        public void EnumSelected(int literal) { _scalar = literal; }

        public void BoolSelected(bool value) { _scalar = value ? 1 : 0; }

        public void NullSelected() { }

        public void ValueCompleted()
        {
            switch (_tool)
            {
                case 0:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.EventStunned; break;
                                case 1: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.EventDead; break;
                                case 2: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.EventLowHealth; break;
                                case 3: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.InputHitButton; break;
                                case 4: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.InputJumpButton; break;
                                case 5: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.ClipIntroClip; break;
                                case 6: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.ClipLoopClip; break;
                                case 7: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.AreaFireZone; break;
                                case 8: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.TouchGround; break;
                                case 9: Command.RuleWhen.Trigger = global::Bond.Lego.SayTrigger.TriggerPad; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            Command.RuleWhen.Ends = _scalar != 0;
                            Command.Presence |= 0x2u;
                            break;
                        }
                    }
                    break;
                case 1:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.MaxHealth; break;
                                case 1: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Power; break;
                                case 2: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.MaxJumps; break;
                                case 3: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.RegenRate; break;
                                case 4: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.ThornsRate; break;
                                case 5: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.ConvertRate; break;
                                case 6: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.LifestealRate; break;
                                case 7: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Strength; break;
                                case 8: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.RageBonus; break;
                                case 9: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Health; break;
                                case 10: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Kind; break;
                                case 11: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Owner; break;
                                case 12: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.PoisonTicks; break;
                                case 13: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.RegenCard; break;
                                case 14: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Shield; break;
                                case 15: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Lifesteal; break;
                                case 16: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Thorns; break;
                                case 17: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.ImmuneCharges; break;
                                case 18: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.ImmuneMask; break;
                                case 19: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.KindMask; break;
                                case 20: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.StunTicks; break;
                                case 21: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Moves; break;
                                case 22: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Jumps; break;
                                case 23: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.JumpsDone; break;
                                case 24: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Cooldown; break;
                                case 25: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Casts; break;
                                case 26: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.HitStreak; break;
                                case 27: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.CritCard; break;
                                case 28: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Execute; break;
                                case 29: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.ReviveCharges; break;
                                case 30: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Converter; break;
                                case 31: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.FireTaken; break;
                                case 32: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.RageStacks; break;
                                case 33: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.SnapPower; break;
                                case 34: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.HealPerHit; break;
                                case 35: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.OwnerOnlyHeal; break;
                                case 36: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.SniperWard; break;
                                case 37: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Leech; break;
                                case 38: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.CoreTraining; break;
                                case 39: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.LeapsDone; break;
                                case 40: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.Fury; break;
                                case 41: Command.RuleIfValue.Stat = global::Bond.Lego.SayLane.CritRoll; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleIfValue.Op = global::Bond.Lego.SayCmp.Lt; break;
                                case 1: Command.RuleIfValue.Op = global::Bond.Lego.SayCmp.Le; break;
                                case 2: Command.RuleIfValue.Op = global::Bond.Lego.SayCmp.Gt; break;
                                case 3: Command.RuleIfValue.Op = global::Bond.Lego.SayCmp.Ge; break;
                                case 4: Command.RuleIfValue.Op = global::Bond.Lego.SayCmp.Eq; break;
                                case 5: Command.RuleIfValue.Op = global::Bond.Lego.SayCmp.Ne; break;
                            }
                            Command.Presence |= 0x2u;
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number1_2, out int used1_2) && used1_2 == _number.Length)
                            {
                                Command.RuleIfValue.Value = number1_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                        case 3:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleIfValue.Unit = global::Bond.Lego.SayUnit.Points; break;
                                case 1: Command.RuleIfValue.Unit = global::Bond.Lego.SayUnit.Percent; break;
                            }
                            Command.Presence |= 0x8u;
                            break;
                        }
                        case 4:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.MaxHealth; break;
                                case 1: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Power; break;
                                case 2: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.MaxJumps; break;
                                case 3: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.RegenRate; break;
                                case 4: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.ThornsRate; break;
                                case 5: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.ConvertRate; break;
                                case 6: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.LifestealRate; break;
                                case 7: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Strength; break;
                                case 8: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.RageBonus; break;
                                case 9: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Health; break;
                                case 10: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Kind; break;
                                case 11: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Owner; break;
                                case 12: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.PoisonTicks; break;
                                case 13: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.RegenCard; break;
                                case 14: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Shield; break;
                                case 15: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Lifesteal; break;
                                case 16: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Thorns; break;
                                case 17: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.ImmuneCharges; break;
                                case 18: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.ImmuneMask; break;
                                case 19: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.KindMask; break;
                                case 20: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.StunTicks; break;
                                case 21: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Moves; break;
                                case 22: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Jumps; break;
                                case 23: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.JumpsDone; break;
                                case 24: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Cooldown; break;
                                case 25: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Casts; break;
                                case 26: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.HitStreak; break;
                                case 27: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.CritCard; break;
                                case 28: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Execute; break;
                                case 29: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.ReviveCharges; break;
                                case 30: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Converter; break;
                                case 31: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.FireTaken; break;
                                case 32: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.RageStacks; break;
                                case 33: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.SnapPower; break;
                                case 34: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.HealPerHit; break;
                                case 35: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.OwnerOnlyHeal; break;
                                case 36: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.SniperWard; break;
                                case 37: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Leech; break;
                                case 38: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.CoreTraining; break;
                                case 39: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.LeapsDone; break;
                                case 40: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.Fury; break;
                                case 41: Command.RuleIfValue.OfStat = global::Bond.Lego.SayLane.CritRoll; break;
                            }
                            Command.Presence |= 0x10u;
                            break;
                        }
                    }
                    break;
                case 2:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleIfHas.Ev = global::Bond.Lego.SayEvent.Stunned; break;
                                case 1: Command.RuleIfHas.Ev = global::Bond.Lego.SayEvent.Dead; break;
                                case 2: Command.RuleIfHas.Ev = global::Bond.Lego.SayEvent.LowHealth; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            Command.RuleIfHas.Active = _scalar != 0;
                            Command.Presence |= 0x2u;
                            break;
                        }
                    }
                    break;
                case 3:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Hit; break;
                                case 1: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Heal; break;
                                case 2: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.FireHit; break;
                                case 3: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.BoostPower; break;
                                case 4: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Stun; break;
                                case 5: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.PlayTl; break;
                                case 6: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.PlaceAura; break;
                                case 7: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.PlayMotion; break;
                                case 8: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.RevokePower; break;
                                case 9: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Undo; break;
                                case 10: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.RevokeAll; break;
                                case 11: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.ArmReactor; break;
                                case 12: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.StopTl; break;
                                case 13: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.StopMotion; break;
                                case 14: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.RemoveAura; break;
                                case 15: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.MoveAura; break;
                                case 16: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.SetAuraGain; break;
                                case 17: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Launch; break;
                                case 18: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Shove; break;
                                case 19: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Phase; break;
                                case 20: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.SlowTime; break;
                                case 21: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.Teleport; break;
                                case 22: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.PauseTl; break;
                                case 23: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.ResumeTl; break;
                                case 24: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.ReverseTl; break;
                                case 25: Command.RuleThen.Verb = global::Bond.Lego.SayVerb.SeekTl; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number3_1, out int used3_1) && used3_1 == _number.Length)
                            {
                                Command.RuleThen.Amount = number3_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number3_2, out int used3_2) && used3_2 == _number.Length)
                            {
                                Command.RuleThen.Frames = number3_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                        case 3:
                        {
                            Command.RuleThen.OnSelf = _scalar != 0;
                            Command.Presence |= 0x8u;
                            break;
                        }
                    }
                    break;
                case 4:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleFor.Cls = global::Bond.Lego.SayClass.Any; break;
                                case 1: Command.RuleFor.Cls = global::Bond.Lego.SayClass.Unit; break;
                                case 2: Command.RuleFor.Cls = global::Bond.Lego.SayClass.Template; break;
                                case 3: Command.RuleFor.Cls = global::Bond.Lego.SayClass.Holds; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number4_1, out int used4_1) && used4_1 == _number.Length)
                            {
                                Command.RuleFor.Arg = number4_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 5:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RuleHold.Hold = global::Bond.Lego.SayHold.Unset; break;
                                case 1: Command.RuleHold.Hold = global::Bond.Lego.SayHold.EveryTime; break;
                                case 2: Command.RuleHold.Hold = global::Bond.Lego.SayHold.Once; break;
                                case 3: Command.RuleHold.Hold = global::Bond.Lego.SayHold.While; break;
                                case 4: Command.RuleHold.Hold = global::Bond.Lego.SayHold.Frames; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number5_1, out int used5_1) && used5_1 == _number.Length)
                            {
                                Command.RuleHold.Frames = number5_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
            }
        }

        public void CallCompleted()
        {
            _ready = true;
            CallCount++;
        }

    }

    public static class BondGeneratedRuleCommands
    {
        public const int ToolCount = 10;

        static readonly byte[] SchemaBytes = new byte[] { 91, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 119, 104, 101, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 116, 97, 114, 116, 32, 97, 32, 114, 117, 108, 101, 32, 119, 105, 116, 104, 32, 116, 104, 101, 32, 101, 118, 101, 110, 116, 44, 32, 105, 110, 112, 117, 116, 44, 32, 99, 108, 105, 112, 44, 32, 111, 114, 32, 97, 114, 101, 97, 32, 116, 114, 105, 103, 103, 101, 114, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 116, 114, 105, 103, 103, 101, 114, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 84, 114, 105, 103, 103, 101, 114, 32, 115, 111, 117, 114, 99, 101, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 101, 118, 101, 110, 116, 95, 115, 116, 117, 110, 110, 101, 100, 34, 44, 34, 101, 118, 101, 110, 116, 95, 100, 101, 97, 100, 34, 44, 34, 101, 118, 101, 110, 116, 95, 108, 111, 119, 95, 104, 101, 97, 108, 116, 104, 34, 44, 34, 105, 110, 112, 117, 116, 95, 104, 105, 116, 95, 98, 117, 116, 116, 111, 110, 34, 44, 34, 105, 110, 112, 117, 116, 95, 106, 117, 109, 112, 95, 98, 117, 116, 116, 111, 110, 34, 44, 34, 99, 108, 105, 112, 95, 105, 110, 116, 114, 111, 95, 99, 108, 105, 112, 34, 44, 34, 99, 108, 105, 112, 95, 108, 111, 111, 112, 95, 99, 108, 105, 112, 34, 44, 34, 97, 114, 101, 97, 95, 102, 105, 114, 101, 95, 122, 111, 110, 101, 34, 44, 34, 116, 111, 117, 99, 104, 95, 103, 114, 111, 117, 110, 100, 34, 44, 34, 116, 114, 105, 103, 103, 101, 114, 95, 112, 97, 100, 34, 93, 125, 44, 34, 101, 110, 100, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 98, 111, 111, 108, 101, 97, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 70, 105, 114, 101, 32, 119, 104, 101, 110, 32, 101, 110, 100, 105, 110, 103, 32, 105, 110, 115, 116, 101, 97, 100, 32, 111, 102, 32, 115, 116, 97, 114, 116, 105, 110, 103, 34, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 116, 114, 105, 103, 103, 101, 114, 34, 93, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 105, 102, 95, 118, 97, 108, 117, 101, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 65, 100, 100, 32, 97, 32, 110, 117, 109, 101, 114, 105, 99, 32, 115, 116, 97, 116, 32, 111, 114, 32, 105, 110, 116, 114, 105, 110, 115, 105, 99, 32, 99, 111, 110, 100, 105, 116, 105, 111, 110, 32, 116, 111, 32, 116, 104, 101, 32, 114, 117, 108, 101, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 115, 116, 97, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 116, 97, 116, 32, 111, 114, 32, 105, 110, 116, 114, 105, 110, 115, 105, 99, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 97, 120, 95, 104, 101, 97, 108, 116, 104, 34, 44, 34, 112, 111, 119, 101, 114, 34, 44, 34, 109, 97, 120, 95, 106, 117, 109, 112, 115, 34, 44, 34, 114, 101, 103, 101, 110, 95, 114, 97, 116, 101, 34, 44, 34, 116, 104, 111, 114, 110, 115, 95, 114, 97, 116, 101, 34, 44, 34, 99, 111, 110, 118, 101, 114, 116, 95, 114, 97, 116, 101, 34, 44, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 95, 114, 97, 116, 101, 34, 44, 34, 115, 116, 114, 101, 110, 103, 116, 104, 34, 44, 34, 114, 97, 103, 101, 95, 98, 111, 110, 117, 115, 34, 44, 34, 104, 101, 97, 108, 116, 104, 34, 44, 34, 107, 105, 110, 100, 34, 44, 34, 111, 119, 110, 101, 114, 34, 44, 34, 112, 111, 105, 115, 111, 110, 95, 116, 105, 99, 107, 115, 34, 44, 34, 114, 101, 103, 101, 110, 95, 99, 97, 114, 100, 34, 44, 34, 115, 104, 105, 101, 108, 100, 34, 44, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 34, 44, 34, 116, 104, 111, 114, 110, 115, 34, 44, 34, 105, 109, 109, 117, 110, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 44, 34, 105, 109, 109, 117, 110, 101, 95, 109, 97, 115, 107, 34, 44, 34, 107, 105, 110, 100, 95, 109, 97, 115, 107, 34, 44, 34, 115, 116, 117, 110, 95, 116, 105, 99, 107, 115, 34, 44, 34, 109, 111, 118, 101, 115, 34, 44, 34, 106, 117, 109, 112, 115, 34, 44, 34, 106, 117, 109, 112, 115, 95, 100, 111, 110, 101, 34, 44, 34, 99, 111, 111, 108, 100, 111, 119, 110, 34, 44, 34, 99, 97, 115, 116, 115, 34, 44, 34, 104, 105, 116, 95, 115, 116, 114, 101, 97, 107, 34, 44, 34, 99, 114, 105, 116, 95, 99, 97, 114, 100, 34, 44, 34, 101, 120, 101, 99, 117, 116, 101, 34, 44, 34, 114, 101, 118, 105, 118, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 44, 34, 99, 111, 110, 118, 101, 114, 116, 101, 114, 34, 44, 34, 102, 105, 114, 101, 95, 116, 97, 107, 101, 110, 34, 44, 34, 114, 97, 103, 101, 95, 115, 116, 97, 99, 107, 115, 34, 44, 34, 115, 110, 97, 112, 95, 112, 111, 119, 101, 114, 34, 44, 34, 104, 101, 97, 108, 95, 112, 101, 114, 95, 104, 105, 116, 34, 44, 34, 111, 119, 110, 101, 114, 95, 111, 110, 108, 121, 95, 104, 101, 97, 108, 34, 44, 34, 115, 110, 105, 112, 101, 114, 95, 119, 97, 114, 100, 34, 44, 34, 108, 101, 101, 99, 104, 34, 44, 34, 99, 111, 114, 101, 95, 116, 114, 97, 105, 110, 105, 110, 103, 34, 44, 34, 108, 101, 97, 112, 115, 95, 100, 111, 110, 101, 34, 44, 34, 102, 117, 114, 121, 34, 44, 34, 99, 114, 105, 116, 95, 114, 111, 108, 108, 34, 93, 125, 44, 34, 111, 112, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 67, 111, 109, 112, 97, 114, 105, 115, 111, 110, 32, 111, 112, 101, 114, 97, 116, 111, 114, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 108, 116, 34, 44, 34, 108, 101, 34, 44, 34, 103, 116, 34, 44, 34, 103, 101, 34, 44, 34, 101, 113, 34, 44, 34, 110, 101, 34, 93, 125, 44, 34, 118, 97, 108, 117, 101, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 86, 97, 108, 117, 101, 32, 111, 114, 32, 112, 101, 114, 99, 101, 110, 116, 97, 103, 101, 34, 125, 44, 34, 117, 110, 105, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 80, 111, 105, 110, 116, 115, 32, 111, 114, 32, 112, 101, 114, 99, 101, 110, 116, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 112, 111, 105, 110, 116, 115, 34, 44, 34, 112, 101, 114, 99, 101, 110, 116, 34, 93, 125, 44, 34, 111, 102, 95, 115, 116, 97, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 101, 110, 111, 109, 105, 110, 97, 116, 111, 114, 32, 115, 116, 97, 116, 32, 119, 104, 101, 110, 32, 112, 101, 114, 99, 101, 110, 116, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 97, 120, 95, 104, 101, 97, 108, 116, 104, 34, 44, 34, 112, 111, 119, 101, 114, 34, 44, 34, 109, 97, 120, 95, 106, 117, 109, 112, 115, 34, 44, 34, 114, 101, 103, 101, 110, 95, 114, 97, 116, 101, 34, 44, 34, 116, 104, 111, 114, 110, 115, 95, 114, 97, 116, 101, 34, 44, 34, 99, 111, 110, 118, 101, 114, 116, 95, 114, 97, 116, 101, 34, 44, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 95, 114, 97, 116, 101, 34, 44, 34, 115, 116, 114, 101, 110, 103, 116, 104, 34, 44, 34, 114, 97, 103, 101, 95, 98, 111, 110, 117, 115, 34, 44, 34, 104, 101, 97, 108, 116, 104, 34, 44, 34, 107, 105, 110, 100, 34, 44, 34, 111, 119, 110, 101, 114, 34, 44, 34, 112, 111, 105, 115, 111, 110, 95, 116, 105, 99, 107, 115, 34, 44, 34, 114, 101, 103, 101, 110, 95, 99, 97, 114, 100, 34, 44, 34, 115, 104, 105, 101, 108, 100, 34, 44, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 34, 44, 34, 116, 104, 111, 114, 110, 115, 34, 44, 34, 105, 109, 109, 117, 110, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 44, 34, 105, 109, 109, 117, 110, 101, 95, 109, 97, 115, 107, 34, 44, 34, 107, 105, 110, 100, 95, 109, 97, 115, 107, 34, 44, 34, 115, 116, 117, 110, 95, 116, 105, 99, 107, 115, 34, 44, 34, 109, 111, 118, 101, 115, 34, 44, 34, 106, 117, 109, 112, 115, 34, 44, 34, 106, 117, 109, 112, 115, 95, 100, 111, 110, 101, 34, 44, 34, 99, 111, 111, 108, 100, 111, 119, 110, 34, 44, 34, 99, 97, 115, 116, 115, 34, 44, 34, 104, 105, 116, 95, 115, 116, 114, 101, 97, 107, 34, 44, 34, 99, 114, 105, 116, 95, 99, 97, 114, 100, 34, 44, 34, 101, 120, 101, 99, 117, 116, 101, 34, 44, 34, 114, 101, 118, 105, 118, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 44, 34, 99, 111, 110, 118, 101, 114, 116, 101, 114, 34, 44, 34, 102, 105, 114, 101, 95, 116, 97, 107, 101, 110, 34, 44, 34, 114, 97, 103, 101, 95, 115, 116, 97, 99, 107, 115, 34, 44, 34, 115, 110, 97, 112, 95, 112, 111, 119, 101, 114, 34, 44, 34, 104, 101, 97, 108, 95, 112, 101, 114, 95, 104, 105, 116, 34, 44, 34, 111, 119, 110, 101, 114, 95, 111, 110, 108, 121, 95, 104, 101, 97, 108, 34, 44, 34, 115, 110, 105, 112, 101, 114, 95, 119, 97, 114, 100, 34, 44, 34, 108, 101, 101, 99, 104, 34, 44, 34, 99, 111, 114, 101, 95, 116, 114, 97, 105, 110, 105, 110, 103, 34, 44, 34, 108, 101, 97, 112, 115, 95, 100, 111, 110, 101, 34, 44, 34, 102, 117, 114, 121, 34, 44, 34, 99, 114, 105, 116, 95, 114, 111, 108, 108, 34, 93, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 115, 116, 97, 116, 34, 44, 34, 111, 112, 34, 44, 34, 118, 97, 108, 117, 101, 34, 93, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 105, 102, 95, 104, 97, 115, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 65, 100, 100, 32, 97, 110, 32, 101, 118, 101, 110, 116, 32, 111, 114, 32, 102, 108, 97, 103, 32, 112, 114, 101, 115, 101, 110, 99, 101, 32, 99, 111, 110, 100, 105, 116, 105, 111, 110, 32, 116, 111, 32, 116, 104, 101, 32, 114, 117, 108, 101, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 101, 118, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 69, 118, 101, 110, 116, 32, 111, 114, 32, 102, 108, 97, 103, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 115, 116, 117, 110, 110, 101, 100, 34, 44, 34, 100, 101, 97, 100, 34, 44, 34, 108, 111, 119, 95, 104, 101, 97, 108, 116, 104, 34, 93, 125, 44, 34, 97, 99, 116, 105, 118, 101, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 98, 111, 111, 108, 101, 97, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 84, 114, 117, 101, 32, 105, 102, 32, 97, 99, 116, 105, 118, 101, 44, 32, 102, 97, 108, 115, 101, 32, 105, 102, 32, 97, 98, 115, 101, 110, 116, 34, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 101, 118, 34, 93, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 116, 104, 101, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 101, 116, 32, 116, 104, 101, 32, 101, 102, 102, 101, 99, 116, 32, 118, 101, 114, 98, 32, 116, 104, 101, 32, 114, 117, 108, 101, 32, 102, 105, 114, 101, 115, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 118, 101, 114, 98, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 86, 101, 114, 98, 32, 116, 111, 32, 102, 105, 114, 101, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 104, 105, 116, 34, 44, 34, 104, 101, 97, 108, 34, 44, 34, 102, 105, 114, 101, 95, 104, 105, 116, 34, 44, 34, 98, 111, 111, 115, 116, 95, 112, 111, 119, 101, 114, 34, 44, 34, 115, 116, 117, 110, 34, 44, 34, 112, 108, 97, 121, 95, 116, 108, 34, 44, 34, 112, 108, 97, 99, 101, 95, 97, 117, 114, 97, 34, 44, 34, 112, 108, 97, 121, 95, 109, 111, 116, 105, 111, 110, 34, 44, 34, 114, 101, 118, 111, 107, 101, 95, 112, 111, 119, 101, 114, 34, 44, 34, 117, 110, 100, 111, 34, 44, 34, 114, 101, 118, 111, 107, 101, 95, 97, 108, 108, 34, 44, 34, 97, 114, 109, 95, 114, 101, 97, 99, 116, 111, 114, 34, 44, 34, 115, 116, 111, 112, 95, 116, 108, 34, 44, 34, 115, 116, 111, 112, 95, 109, 111, 116, 105, 111, 110, 34, 44, 34, 114, 101, 109, 111, 118, 101, 95, 97, 117, 114, 97, 34, 44, 34, 109, 111, 118, 101, 95, 97, 117, 114, 97, 34, 44, 34, 115, 101, 116, 95, 97, 117, 114, 97, 95, 103, 97, 105, 110, 34, 44, 34, 108, 97, 117, 110, 99, 104, 34, 44, 34, 115, 104, 111, 118, 101, 34, 44, 34, 112, 104, 97, 115, 101, 34, 44, 34, 115, 108, 111, 119, 95, 116, 105, 109, 101, 34, 44, 34, 116, 101, 108, 101, 112, 111, 114, 116, 34, 44, 34, 112, 97, 117, 115, 101, 95, 116, 108, 34, 44, 34, 114, 101, 115, 117, 109, 101, 95, 116, 108, 34, 44, 34, 114, 101, 118, 101, 114, 115, 101, 95, 116, 108, 34, 44, 34, 115, 101, 101, 107, 95, 116, 108, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 65, 109, 111, 117, 110, 116, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 34, 125, 44, 34, 111, 110, 95, 115, 101, 108, 102, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 98, 111, 111, 108, 101, 97, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 84, 97, 114, 103, 101, 116, 32, 115, 101, 108, 102, 32, 105, 110, 115, 116, 101, 97, 100, 32, 111, 102, 32, 116, 114, 105, 103, 103, 101, 114, 32, 115, 117, 98, 106, 101, 99, 116, 34, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 118, 101, 114, 98, 34, 93, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 102, 111, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 112, 101, 99, 105, 102, 121, 32, 119, 104, 111, 32, 116, 104, 101, 32, 114, 117, 108, 101, 32, 97, 112, 112, 108, 105, 101, 115, 32, 116, 111, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 99, 108, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 99, 111, 112, 101, 32, 99, 108, 97, 115, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 97, 110, 121, 34, 44, 34, 117, 110, 105, 116, 34, 44, 34, 116, 101, 109, 112, 108, 97, 116, 101, 34, 44, 34, 104, 111, 108, 100, 115, 34, 93, 125, 44, 34, 97, 114, 103, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 79, 112, 116, 105, 111, 110, 97, 108, 32, 116, 101, 109, 112, 108, 97, 116, 101, 32, 111, 114, 32, 108, 97, 110, 101, 32, 105, 100, 34, 125, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 104, 111, 108, 100, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 112, 101, 99, 105, 102, 121, 32, 104, 111, 119, 32, 108, 111, 110, 103, 32, 116, 104, 101, 32, 114, 117, 108, 101, 32, 101, 102, 102, 101, 99, 116, 32, 104, 111, 108, 100, 115, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 104, 111, 108, 100, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 72, 111, 108, 100, 32, 109, 111, 100, 101, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 117, 110, 115, 101, 116, 34, 44, 34, 101, 118, 101, 114, 121, 95, 116, 105, 109, 101, 34, 44, 34, 111, 110, 99, 101, 34, 44, 34, 119, 104, 105, 108, 101, 34, 44, 34, 102, 114, 97, 109, 101, 115, 34, 93, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 70, 114, 97, 109, 101, 115, 32, 119, 104, 101, 110, 32, 72, 111, 108, 100, 32, 105, 115, 32, 70, 114, 97, 109, 101, 115, 34, 125, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 117, 110, 100, 111, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 85, 110, 100, 111, 32, 116, 104, 101, 32, 108, 97, 115, 116, 32, 99, 108, 97, 117, 115, 101, 32, 111, 102, 32, 116, 104, 101, 32, 99, 117, 114, 114, 101, 110, 116, 32, 114, 117, 108, 101, 32, 100, 114, 97, 102, 116, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 100, 111, 110, 101, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 66, 117, 105, 108, 100, 32, 97, 110, 100, 32, 99, 104, 101, 99, 107, 32, 116, 104, 101, 32, 99, 111, 109, 112, 108, 101, 116, 101, 100, 32, 114, 117, 108, 101, 32, 100, 114, 97, 102, 116, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 99, 111, 110, 102, 105, 114, 109, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 67, 111, 110, 102, 105, 114, 109, 32, 97, 32, 112, 101, 110, 100, 105, 110, 103, 32, 114, 117, 108, 101, 32, 111, 114, 32, 104, 105, 103, 104, 45, 114, 105, 115, 107, 32, 99, 111, 109, 109, 97, 110, 100, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 117, 108, 101, 95, 99, 97, 110, 99, 101, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 67, 97, 110, 99, 101, 108, 32, 116, 104, 101, 32, 112, 101, 110, 100, 105, 110, 103, 32, 114, 117, 108, 101, 32, 111, 114, 32, 99, 111, 109, 109, 97, 110, 100, 46, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 125, 125, 125, 93 };
        public static System.ReadOnlySpan<byte> Schema => SchemaBytes;

        static readonly int[] NodeTable = new int[] { 0, 0, 0, 0, 0, 0, 0, 0, 1, -1, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 6, 0, 0, -1, 0, 0, 0, 0, 7, 0, 0, 0, 1, 0, 0, 0, 11, 0, 0, 0, 0, 0, 0, 0, 10, 10, 0, 0, 0, 0, 0, 0, 8, 10, 0, 0, 0, 0, 0, 0, 7, 2, 0, 1, 0, 0, 0, 0, 8, 42, 10, 0, 0, 0, 0, 0, 8, 6, 52, 0, 0, 0, 0, 0, 8, 2, 58, 0, 0, 0, 0, 0, 8, 42, 60, 0, 0, 0, 0, 0, 7, 5, 2, 7, 0, 0, 0, 0, 8, 3, 102, 0, 0, 0, 0, 0, 7, 2, 7, 1, 0, 0, 0, 0, 8, 26, 105, 0, 0, 0, 0, 0, 7, 4, 9, 1, 0, 0, 0, 0, 8, 4, 131, 0, 0, 0, 0, 0, 7, 2, 13, 0, 0, 0, 0, 0, 8, 5, 135, 0, 0, 0, 0, 0, 7, 2, 15, 0, 0, 0, 0, 0, 7, 0, 17, 0, 0, 0, 0, 0, 7, 0, 17, 0, 0, 0, 0, 0, 7, 0, 17, 0, 0, 0, 0, 0, 7, 0, 17, 0, 0, 0, 0, 0 };
        static readonly int[] PropertyTable = new int[] { 158, 7, 10, 0, 165, 4, 4, 0, 1144, 4, 12, 0, 1148, 2, 13, 0, 1150, 5, 2, 0, 1155, 4, 14, 0, 1159, 7, 15, 0, 1193, 2, 17, 0, 1195, 6, 4, 0, 1466, 4, 19, 0, 1470, 6, 2, 0, 1476, 6, 2, 0, 1482, 7, 4, 0, 1517, 3, 21, 0, 1520, 3, 2, 0, 1563, 4, 23, 0, 1567, 6, 2, 0 };
        static readonly int[] LiteralTable = new int[] { 0, 15, 15, 12, 27, 18, 45, 18, 63, 19, 82, 17, 99, 16, 115, 16, 131, 14, 145, 13, 169, 12, 181, 7, 188, 11, 199, 12, 211, 13, 224, 14, 238, 16, 254, 10, 264, 12, 276, 8, 284, 6, 290, 7, 297, 14, 311, 12, 323, 8, 331, 11, 342, 8, 350, 16, 366, 13, 379, 11, 390, 12, 402, 7, 409, 7, 416, 12, 428, 10, 438, 7, 445, 12, 457, 11, 468, 9, 477, 16, 493, 11, 504, 12, 516, 13, 529, 12, 541, 14, 555, 17, 572, 13, 585, 7, 592, 15, 607, 12, 619, 6, 625, 11, 636, 4, 640, 4, 644, 4, 648, 4, 652, 4, 656, 4, 660, 8, 668, 9, 677, 12, 689, 7, 696, 11, 707, 12, 719, 13, 732, 14, 746, 16, 762, 10, 772, 12, 784, 8, 792, 6, 798, 7, 805, 14, 819, 12, 831, 8, 839, 11, 850, 8, 858, 16, 874, 13, 887, 11, 898, 12, 910, 7, 917, 7, 924, 12, 936, 10, 946, 7, 953, 12, 965, 11, 976, 9, 985, 16, 1001, 11, 1012, 12, 1024, 13, 1037, 12, 1049, 14, 1063, 17, 1080, 13, 1093, 7, 1100, 15, 1115, 12, 1127, 6, 1133, 11, 1166, 9, 1175, 6, 1181, 12, 1201, 5, 1206, 6, 1212, 10, 1222, 13, 1235, 6, 1241, 9, 1250, 12, 1262, 13, 1275, 14, 1289, 6, 1295, 12, 1307, 13, 1320, 9, 1329, 13, 1342, 13, 1355, 11, 1366, 15, 1381, 8, 1389, 7, 1396, 7, 1403, 11, 1414, 10, 1424, 10, 1434, 11, 1445, 12, 1457, 9, 1489, 5, 1494, 6, 1500, 10, 1510, 7, 1523, 7, 1530, 12, 1542, 6, 1548, 7, 1555, 8 };
        static readonly int[] UnionTable = System.Array.Empty<int>();
        static readonly int[] ToolTable = new int[] { 1573, 9, 11, 0, 1582, 13, 16, 0, 1595, 11, 18, 0, 1606, 9, 20, 0, 1615, 8, 22, 0, 1623, 9, 24, 0, 1632, 9, 25, 0, 1641, 9, 26, 0, 1650, 12, 27, 0, 1662, 11, 28, 0 };
        static readonly byte[] ByteTable = new byte[] { 34, 101, 118, 101, 110, 116, 95, 115, 116, 117, 110, 110, 101, 100, 34, 34, 101, 118, 101, 110, 116, 95, 100, 101, 97, 100, 34, 34, 101, 118, 101, 110, 116, 95, 108, 111, 119, 95, 104, 101, 97, 108, 116, 104, 34, 34, 105, 110, 112, 117, 116, 95, 104, 105, 116, 95, 98, 117, 116, 116, 111, 110, 34, 34, 105, 110, 112, 117, 116, 95, 106, 117, 109, 112, 95, 98, 117, 116, 116, 111, 110, 34, 34, 99, 108, 105, 112, 95, 105, 110, 116, 114, 111, 95, 99, 108, 105, 112, 34, 34, 99, 108, 105, 112, 95, 108, 111, 111, 112, 95, 99, 108, 105, 112, 34, 34, 97, 114, 101, 97, 95, 102, 105, 114, 101, 95, 122, 111, 110, 101, 34, 34, 116, 111, 117, 99, 104, 95, 103, 114, 111, 117, 110, 100, 34, 34, 116, 114, 105, 103, 103, 101, 114, 95, 112, 97, 100, 34, 116, 114, 105, 103, 103, 101, 114, 101, 110, 100, 115, 34, 109, 97, 120, 95, 104, 101, 97, 108, 116, 104, 34, 34, 112, 111, 119, 101, 114, 34, 34, 109, 97, 120, 95, 106, 117, 109, 112, 115, 34, 34, 114, 101, 103, 101, 110, 95, 114, 97, 116, 101, 34, 34, 116, 104, 111, 114, 110, 115, 95, 114, 97, 116, 101, 34, 34, 99, 111, 110, 118, 101, 114, 116, 95, 114, 97, 116, 101, 34, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 95, 114, 97, 116, 101, 34, 34, 115, 116, 114, 101, 110, 103, 116, 104, 34, 34, 114, 97, 103, 101, 95, 98, 111, 110, 117, 115, 34, 34, 104, 101, 97, 108, 116, 104, 34, 34, 107, 105, 110, 100, 34, 34, 111, 119, 110, 101, 114, 34, 34, 112, 111, 105, 115, 111, 110, 95, 116, 105, 99, 107, 115, 34, 34, 114, 101, 103, 101, 110, 95, 99, 97, 114, 100, 34, 34, 115, 104, 105, 101, 108, 100, 34, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 34, 34, 116, 104, 111, 114, 110, 115, 34, 34, 105, 109, 109, 117, 110, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 34, 105, 109, 109, 117, 110, 101, 95, 109, 97, 115, 107, 34, 34, 107, 105, 110, 100, 95, 109, 97, 115, 107, 34, 34, 115, 116, 117, 110, 95, 116, 105, 99, 107, 115, 34, 34, 109, 111, 118, 101, 115, 34, 34, 106, 117, 109, 112, 115, 34, 34, 106, 117, 109, 112, 115, 95, 100, 111, 110, 101, 34, 34, 99, 111, 111, 108, 100, 111, 119, 110, 34, 34, 99, 97, 115, 116, 115, 34, 34, 104, 105, 116, 95, 115, 116, 114, 101, 97, 107, 34, 34, 99, 114, 105, 116, 95, 99, 97, 114, 100, 34, 34, 101, 120, 101, 99, 117, 116, 101, 34, 34, 114, 101, 118, 105, 118, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 34, 99, 111, 110, 118, 101, 114, 116, 101, 114, 34, 34, 102, 105, 114, 101, 95, 116, 97, 107, 101, 110, 34, 34, 114, 97, 103, 101, 95, 115, 116, 97, 99, 107, 115, 34, 34, 115, 110, 97, 112, 95, 112, 111, 119, 101, 114, 34, 34, 104, 101, 97, 108, 95, 112, 101, 114, 95, 104, 105, 116, 34, 34, 111, 119, 110, 101, 114, 95, 111, 110, 108, 121, 95, 104, 101, 97, 108, 34, 34, 115, 110, 105, 112, 101, 114, 95, 119, 97, 114, 100, 34, 34, 108, 101, 101, 99, 104, 34, 34, 99, 111, 114, 101, 95, 116, 114, 97, 105, 110, 105, 110, 103, 34, 34, 108, 101, 97, 112, 115, 95, 100, 111, 110, 101, 34, 34, 102, 117, 114, 121, 34, 34, 99, 114, 105, 116, 95, 114, 111, 108, 108, 34, 34, 108, 116, 34, 34, 108, 101, 34, 34, 103, 116, 34, 34, 103, 101, 34, 34, 101, 113, 34, 34, 110, 101, 34, 34, 112, 111, 105, 110, 116, 115, 34, 34, 112, 101, 114, 99, 101, 110, 116, 34, 34, 109, 97, 120, 95, 104, 101, 97, 108, 116, 104, 34, 34, 112, 111, 119, 101, 114, 34, 34, 109, 97, 120, 95, 106, 117, 109, 112, 115, 34, 34, 114, 101, 103, 101, 110, 95, 114, 97, 116, 101, 34, 34, 116, 104, 111, 114, 110, 115, 95, 114, 97, 116, 101, 34, 34, 99, 111, 110, 118, 101, 114, 116, 95, 114, 97, 116, 101, 34, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 95, 114, 97, 116, 101, 34, 34, 115, 116, 114, 101, 110, 103, 116, 104, 34, 34, 114, 97, 103, 101, 95, 98, 111, 110, 117, 115, 34, 34, 104, 101, 97, 108, 116, 104, 34, 34, 107, 105, 110, 100, 34, 34, 111, 119, 110, 101, 114, 34, 34, 112, 111, 105, 115, 111, 110, 95, 116, 105, 99, 107, 115, 34, 34, 114, 101, 103, 101, 110, 95, 99, 97, 114, 100, 34, 34, 115, 104, 105, 101, 108, 100, 34, 34, 108, 105, 102, 101, 115, 116, 101, 97, 108, 34, 34, 116, 104, 111, 114, 110, 115, 34, 34, 105, 109, 109, 117, 110, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 34, 105, 109, 109, 117, 110, 101, 95, 109, 97, 115, 107, 34, 34, 107, 105, 110, 100, 95, 109, 97, 115, 107, 34, 34, 115, 116, 117, 110, 95, 116, 105, 99, 107, 115, 34, 34, 109, 111, 118, 101, 115, 34, 34, 106, 117, 109, 112, 115, 34, 34, 106, 117, 109, 112, 115, 95, 100, 111, 110, 101, 34, 34, 99, 111, 111, 108, 100, 111, 119, 110, 34, 34, 99, 97, 115, 116, 115, 34, 34, 104, 105, 116, 95, 115, 116, 114, 101, 97, 107, 34, 34, 99, 114, 105, 116, 95, 99, 97, 114, 100, 34, 34, 101, 120, 101, 99, 117, 116, 101, 34, 34, 114, 101, 118, 105, 118, 101, 95, 99, 104, 97, 114, 103, 101, 115, 34, 34, 99, 111, 110, 118, 101, 114, 116, 101, 114, 34, 34, 102, 105, 114, 101, 95, 116, 97, 107, 101, 110, 34, 34, 114, 97, 103, 101, 95, 115, 116, 97, 99, 107, 115, 34, 34, 115, 110, 97, 112, 95, 112, 111, 119, 101, 114, 34, 34, 104, 101, 97, 108, 95, 112, 101, 114, 95, 104, 105, 116, 34, 34, 111, 119, 110, 101, 114, 95, 111, 110, 108, 121, 95, 104, 101, 97, 108, 34, 34, 115, 110, 105, 112, 101, 114, 95, 119, 97, 114, 100, 34, 34, 108, 101, 101, 99, 104, 34, 34, 99, 111, 114, 101, 95, 116, 114, 97, 105, 110, 105, 110, 103, 34, 34, 108, 101, 97, 112, 115, 95, 100, 111, 110, 101, 34, 34, 102, 117, 114, 121, 34, 34, 99, 114, 105, 116, 95, 114, 111, 108, 108, 34, 115, 116, 97, 116, 111, 112, 118, 97, 108, 117, 101, 117, 110, 105, 116, 111, 102, 95, 115, 116, 97, 116, 34, 115, 116, 117, 110, 110, 101, 100, 34, 34, 100, 101, 97, 100, 34, 34, 108, 111, 119, 95, 104, 101, 97, 108, 116, 104, 34, 101, 118, 97, 99, 116, 105, 118, 101, 34, 104, 105, 116, 34, 34, 104, 101, 97, 108, 34, 34, 102, 105, 114, 101, 95, 104, 105, 116, 34, 34, 98, 111, 111, 115, 116, 95, 112, 111, 119, 101, 114, 34, 34, 115, 116, 117, 110, 34, 34, 112, 108, 97, 121, 95, 116, 108, 34, 34, 112, 108, 97, 99, 101, 95, 97, 117, 114, 97, 34, 34, 112, 108, 97, 121, 95, 109, 111, 116, 105, 111, 110, 34, 34, 114, 101, 118, 111, 107, 101, 95, 112, 111, 119, 101, 114, 34, 34, 117, 110, 100, 111, 34, 34, 114, 101, 118, 111, 107, 101, 95, 97, 108, 108, 34, 34, 97, 114, 109, 95, 114, 101, 97, 99, 116, 111, 114, 34, 34, 115, 116, 111, 112, 95, 116, 108, 34, 34, 115, 116, 111, 112, 95, 109, 111, 116, 105, 111, 110, 34, 34, 114, 101, 109, 111, 118, 101, 95, 97, 117, 114, 97, 34, 34, 109, 111, 118, 101, 95, 97, 117, 114, 97, 34, 34, 115, 101, 116, 95, 97, 117, 114, 97, 95, 103, 97, 105, 110, 34, 34, 108, 97, 117, 110, 99, 104, 34, 34, 115, 104, 111, 118, 101, 34, 34, 112, 104, 97, 115, 101, 34, 34, 115, 108, 111, 119, 95, 116, 105, 109, 101, 34, 34, 116, 101, 108, 101, 112, 111, 114, 116, 34, 34, 112, 97, 117, 115, 101, 95, 116, 108, 34, 34, 114, 101, 115, 117, 109, 101, 95, 116, 108, 34, 34, 114, 101, 118, 101, 114, 115, 101, 95, 116, 108, 34, 34, 115, 101, 101, 107, 95, 116, 108, 34, 118, 101, 114, 98, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 115, 111, 110, 95, 115, 101, 108, 102, 34, 97, 110, 121, 34, 34, 117, 110, 105, 116, 34, 34, 116, 101, 109, 112, 108, 97, 116, 101, 34, 34, 104, 111, 108, 100, 115, 34, 99, 108, 115, 97, 114, 103, 34, 117, 110, 115, 101, 116, 34, 34, 101, 118, 101, 114, 121, 95, 116, 105, 109, 101, 34, 34, 111, 110, 99, 101, 34, 34, 119, 104, 105, 108, 101, 34, 34, 102, 114, 97, 109, 101, 115, 34, 104, 111, 108, 100, 102, 114, 97, 109, 101, 115, 114, 117, 108, 101, 95, 119, 104, 101, 110, 114, 117, 108, 101, 95, 105, 102, 95, 118, 97, 108, 117, 101, 114, 117, 108, 101, 95, 105, 102, 95, 104, 97, 115, 114, 117, 108, 101, 95, 116, 104, 101, 110, 114, 117, 108, 101, 95, 102, 111, 114, 114, 117, 108, 101, 95, 104, 111, 108, 100, 114, 117, 108, 101, 95, 117, 110, 100, 111, 114, 117, 108, 101, 95, 100, 111, 110, 101, 114, 117, 108, 101, 95, 99, 111, 110, 102, 105, 114, 109, 114, 117, 108, 101, 95, 99, 97, 110, 99, 101, 108 };
        public const int GrammarRoot = 9;
        public const int GrammarToolCount = 10;
        public static System.ReadOnlySpan<int> GrammarNodes => NodeTable;
        public static System.ReadOnlySpan<int> GrammarProperties => PropertyTable;
        public static System.ReadOnlySpan<int> GrammarLiterals => LiteralTable;
        public static System.ReadOnlySpan<int> GrammarUnions => UnionTable;
        public static System.ReadOnlySpan<int> GrammarTools => ToolTable;
        public static System.ReadOnlySpan<byte> GrammarBytes => ByteTable;

        public static void Dispatch<THandler>(ref THandler handler, in BondGeneratedRuleCommand command) where THandler : struct, global::Bond.Lego.IBondGeneratedRuleCommands
        {
            switch (command.Kind)
            {
                case BondGeneratedRuleCommandKind.RuleWhen:
                    handler.RuleWhen(command.RuleWhen.Trigger, (command.Presence & 0x2u) != 0 ? command.RuleWhen.Ends : false);
                    break;
                case BondGeneratedRuleCommandKind.RuleIfValue:
                    handler.RuleIfValue(command.RuleIfValue.Stat, command.RuleIfValue.Op, command.RuleIfValue.Value, (command.Presence & 0x8u) != 0 ? command.RuleIfValue.Unit : global::Bond.Lego.SayUnit.Points, (command.Presence & 0x10u) != 0 ? command.RuleIfValue.OfStat : global::Bond.Lego.SayLane.MaxHealth);
                    break;
                case BondGeneratedRuleCommandKind.RuleIfHas:
                    handler.RuleIfHas(command.RuleIfHas.Ev, (command.Presence & 0x2u) != 0 ? command.RuleIfHas.Active : true);
                    break;
                case BondGeneratedRuleCommandKind.RuleThen:
                    handler.RuleThen(command.RuleThen.Verb, (command.Presence & 0x2u) != 0 ? command.RuleThen.Amount : 0, (command.Presence & 0x4u) != 0 ? command.RuleThen.Frames : 0, (command.Presence & 0x8u) != 0 ? command.RuleThen.OnSelf : true);
                    break;
                case BondGeneratedRuleCommandKind.RuleFor:
                    handler.RuleFor((command.Presence & 0x1u) != 0 ? command.RuleFor.Cls : global::Bond.Lego.SayClass.Any, (command.Presence & 0x2u) != 0 ? command.RuleFor.Arg : 0);
                    break;
                case BondGeneratedRuleCommandKind.RuleHold:
                    handler.RuleHold((command.Presence & 0x1u) != 0 ? command.RuleHold.Hold : global::Bond.Lego.SayHold.Unset, (command.Presence & 0x2u) != 0 ? command.RuleHold.Frames : 0);
                    break;
                case BondGeneratedRuleCommandKind.RuleUndo:
                    handler.RuleUndo();
                    break;
                case BondGeneratedRuleCommandKind.RuleDone:
                    handler.RuleDone();
                    break;
                case BondGeneratedRuleCommandKind.RuleConfirm:
                    handler.RuleConfirm();
                    break;
                case BondGeneratedRuleCommandKind.RuleCancel:
                    handler.RuleCancel();
                    break;
            }
        }

        public static bool TryBind(in global::Needle.FunctionCall call, out BondGeneratedRuleCommand command)
        {
            command = default;
            switch (call.Name)
            {
                case "rule_when":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleWhen;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "trigger":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleWhen.Trigger = Bond_Lego_SayTriggerFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "ends":
                                    if (member.Value.Kind == global::Needle.JsonKind.Bool)
                                    {
                                        command.RuleWhen.Ends = member.Value.Boolean;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "rule_if_value":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleIfValue;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "stat":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleIfValue.Stat = Bond_Lego_SayLaneFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "op":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleIfValue.Op = Bond_Lego_SayCmpFrom(member.Value.Text);
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "value":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.RuleIfValue.Value = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                                case "unit":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleIfValue.Unit = Bond_Lego_SayUnitFrom(member.Value.Text);
                                        command.Presence |= 0x8u;
                                    }
                                    break;
                                case "of_stat":
                                case "ofStat":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleIfValue.OfStat = Bond_Lego_SayLaneFrom(member.Value.Text);
                                        command.Presence |= 0x10u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "rule_if_has":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleIfHas;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "ev":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleIfHas.Ev = Bond_Lego_SayEventFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "active":
                                    if (member.Value.Kind == global::Needle.JsonKind.Bool)
                                    {
                                        command.RuleIfHas.Active = member.Value.Boolean;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "rule_then":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleThen;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "verb":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleThen.Verb = Bond_Lego_SayVerbFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.RuleThen.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.RuleThen.Frames = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                                case "on_self":
                                case "onSelf":
                                    if (member.Value.Kind == global::Needle.JsonKind.Bool)
                                    {
                                        command.RuleThen.OnSelf = member.Value.Boolean;
                                        command.Presence |= 0x8u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "rule_for":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleFor;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "cls":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleFor.Cls = Bond_Lego_SayClassFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "arg":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.RuleFor.Arg = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "rule_hold":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleHold;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "hold":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RuleHold.Hold = Bond_Lego_SayHoldFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.RuleHold.Frames = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "rule_undo":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleUndo;
                    return true;
                }
                case "rule_done":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleDone;
                    return true;
                }
                case "rule_confirm":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleConfirm;
                    return true;
                }
                case "rule_cancel":
                {
                    command.Kind = BondGeneratedRuleCommandKind.RuleCancel;
                    return true;
                }
                default: return false;
            }
        }

        static global::Bond.Lego.SayTrigger Bond_Lego_SayTriggerFrom(string text)
        {
            switch (text)
            {
                case "event_stunned": return global::Bond.Lego.SayTrigger.EventStunned;
                case "event_dead": return global::Bond.Lego.SayTrigger.EventDead;
                case "event_low_health": return global::Bond.Lego.SayTrigger.EventLowHealth;
                case "input_hit_button": return global::Bond.Lego.SayTrigger.InputHitButton;
                case "input_jump_button": return global::Bond.Lego.SayTrigger.InputJumpButton;
                case "clip_intro_clip": return global::Bond.Lego.SayTrigger.ClipIntroClip;
                case "clip_loop_clip": return global::Bond.Lego.SayTrigger.ClipLoopClip;
                case "area_fire_zone": return global::Bond.Lego.SayTrigger.AreaFireZone;
                case "touch_ground": return global::Bond.Lego.SayTrigger.TouchGround;
                case "trigger_pad": return global::Bond.Lego.SayTrigger.TriggerPad;
                default: return default;
            }
        }

        static global::Bond.Lego.SayLane Bond_Lego_SayLaneFrom(string text)
        {
            switch (text)
            {
                case "max_health": return global::Bond.Lego.SayLane.MaxHealth;
                case "power": return global::Bond.Lego.SayLane.Power;
                case "max_jumps": return global::Bond.Lego.SayLane.MaxJumps;
                case "regen_rate": return global::Bond.Lego.SayLane.RegenRate;
                case "thorns_rate": return global::Bond.Lego.SayLane.ThornsRate;
                case "convert_rate": return global::Bond.Lego.SayLane.ConvertRate;
                case "lifesteal_rate": return global::Bond.Lego.SayLane.LifestealRate;
                case "strength": return global::Bond.Lego.SayLane.Strength;
                case "rage_bonus": return global::Bond.Lego.SayLane.RageBonus;
                case "health": return global::Bond.Lego.SayLane.Health;
                case "kind": return global::Bond.Lego.SayLane.Kind;
                case "owner": return global::Bond.Lego.SayLane.Owner;
                case "poison_ticks": return global::Bond.Lego.SayLane.PoisonTicks;
                case "regen_card": return global::Bond.Lego.SayLane.RegenCard;
                case "shield": return global::Bond.Lego.SayLane.Shield;
                case "lifesteal": return global::Bond.Lego.SayLane.Lifesteal;
                case "thorns": return global::Bond.Lego.SayLane.Thorns;
                case "immune_charges": return global::Bond.Lego.SayLane.ImmuneCharges;
                case "immune_mask": return global::Bond.Lego.SayLane.ImmuneMask;
                case "kind_mask": return global::Bond.Lego.SayLane.KindMask;
                case "stun_ticks": return global::Bond.Lego.SayLane.StunTicks;
                case "moves": return global::Bond.Lego.SayLane.Moves;
                case "jumps": return global::Bond.Lego.SayLane.Jumps;
                case "jumps_done": return global::Bond.Lego.SayLane.JumpsDone;
                case "cooldown": return global::Bond.Lego.SayLane.Cooldown;
                case "casts": return global::Bond.Lego.SayLane.Casts;
                case "hit_streak": return global::Bond.Lego.SayLane.HitStreak;
                case "crit_card": return global::Bond.Lego.SayLane.CritCard;
                case "execute": return global::Bond.Lego.SayLane.Execute;
                case "revive_charges": return global::Bond.Lego.SayLane.ReviveCharges;
                case "converter": return global::Bond.Lego.SayLane.Converter;
                case "fire_taken": return global::Bond.Lego.SayLane.FireTaken;
                case "rage_stacks": return global::Bond.Lego.SayLane.RageStacks;
                case "snap_power": return global::Bond.Lego.SayLane.SnapPower;
                case "heal_per_hit": return global::Bond.Lego.SayLane.HealPerHit;
                case "owner_only_heal": return global::Bond.Lego.SayLane.OwnerOnlyHeal;
                case "sniper_ward": return global::Bond.Lego.SayLane.SniperWard;
                case "leech": return global::Bond.Lego.SayLane.Leech;
                case "core_training": return global::Bond.Lego.SayLane.CoreTraining;
                case "leaps_done": return global::Bond.Lego.SayLane.LeapsDone;
                case "fury": return global::Bond.Lego.SayLane.Fury;
                case "crit_roll": return global::Bond.Lego.SayLane.CritRoll;
                default: return default;
            }
        }

        static global::Bond.Lego.SayCmp Bond_Lego_SayCmpFrom(string text)
        {
            switch (text)
            {
                case "lt": return global::Bond.Lego.SayCmp.Lt;
                case "le": return global::Bond.Lego.SayCmp.Le;
                case "gt": return global::Bond.Lego.SayCmp.Gt;
                case "ge": return global::Bond.Lego.SayCmp.Ge;
                case "eq": return global::Bond.Lego.SayCmp.Eq;
                case "ne": return global::Bond.Lego.SayCmp.Ne;
                default: return default;
            }
        }

        static global::Bond.Lego.SayUnit Bond_Lego_SayUnitFrom(string text)
        {
            switch (text)
            {
                case "points": return global::Bond.Lego.SayUnit.Points;
                case "percent": return global::Bond.Lego.SayUnit.Percent;
                default: return default;
            }
        }

        static global::Bond.Lego.SayEvent Bond_Lego_SayEventFrom(string text)
        {
            switch (text)
            {
                case "stunned": return global::Bond.Lego.SayEvent.Stunned;
                case "dead": return global::Bond.Lego.SayEvent.Dead;
                case "low_health": return global::Bond.Lego.SayEvent.LowHealth;
                default: return default;
            }
        }

        static global::Bond.Lego.SayVerb Bond_Lego_SayVerbFrom(string text)
        {
            switch (text)
            {
                case "hit": return global::Bond.Lego.SayVerb.Hit;
                case "heal": return global::Bond.Lego.SayVerb.Heal;
                case "fire_hit": return global::Bond.Lego.SayVerb.FireHit;
                case "boost_power": return global::Bond.Lego.SayVerb.BoostPower;
                case "stun": return global::Bond.Lego.SayVerb.Stun;
                case "play_tl": return global::Bond.Lego.SayVerb.PlayTl;
                case "place_aura": return global::Bond.Lego.SayVerb.PlaceAura;
                case "play_motion": return global::Bond.Lego.SayVerb.PlayMotion;
                case "revoke_power": return global::Bond.Lego.SayVerb.RevokePower;
                case "undo": return global::Bond.Lego.SayVerb.Undo;
                case "revoke_all": return global::Bond.Lego.SayVerb.RevokeAll;
                case "arm_reactor": return global::Bond.Lego.SayVerb.ArmReactor;
                case "stop_tl": return global::Bond.Lego.SayVerb.StopTl;
                case "stop_motion": return global::Bond.Lego.SayVerb.StopMotion;
                case "remove_aura": return global::Bond.Lego.SayVerb.RemoveAura;
                case "move_aura": return global::Bond.Lego.SayVerb.MoveAura;
                case "set_aura_gain": return global::Bond.Lego.SayVerb.SetAuraGain;
                case "launch": return global::Bond.Lego.SayVerb.Launch;
                case "shove": return global::Bond.Lego.SayVerb.Shove;
                case "phase": return global::Bond.Lego.SayVerb.Phase;
                case "slow_time": return global::Bond.Lego.SayVerb.SlowTime;
                case "teleport": return global::Bond.Lego.SayVerb.Teleport;
                case "pause_tl": return global::Bond.Lego.SayVerb.PauseTl;
                case "resume_tl": return global::Bond.Lego.SayVerb.ResumeTl;
                case "reverse_tl": return global::Bond.Lego.SayVerb.ReverseTl;
                case "seek_tl": return global::Bond.Lego.SayVerb.SeekTl;
                default: return default;
            }
        }

        static global::Bond.Lego.SayClass Bond_Lego_SayClassFrom(string text)
        {
            switch (text)
            {
                case "any": return global::Bond.Lego.SayClass.Any;
                case "unit": return global::Bond.Lego.SayClass.Unit;
                case "template": return global::Bond.Lego.SayClass.Template;
                case "holds": return global::Bond.Lego.SayClass.Holds;
                default: return default;
            }
        }

        static global::Bond.Lego.SayHold Bond_Lego_SayHoldFrom(string text)
        {
            switch (text)
            {
                case "unset": return global::Bond.Lego.SayHold.Unset;
                case "every_time": return global::Bond.Lego.SayHold.EveryTime;
                case "once": return global::Bond.Lego.SayHold.Once;
                case "while": return global::Bond.Lego.SayHold.While;
                case "frames": return global::Bond.Lego.SayHold.Frames;
                default: return default;
            }
        }

    }
}
