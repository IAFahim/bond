#nullable enable
namespace Bond.Lego
{
    public enum BondGeneratedCommandKind : byte
    {
        None = 0,
        Hit = 1,
        Heal = 2,
        FireHit = 3,
        BoostPower = 4,
        Stun = 5,
        PlayTl = 6,
        PlaceAura = 7,
        PlayMotion = 8,
        RevokePower = 9,
        Undo = 10,
        RevokeAll = 11,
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

    public struct HitArgs
    {
        public global::Needle.Tools.Utf8Text32 Target;
        public int Amount;
    }

    public struct HealArgs
    {
        public global::Needle.Tools.Utf8Text32 Target;
        public int Amount;
    }

    public struct FireHitArgs
    {
        public global::Needle.Tools.Utf8Text32 Target;
        public int Amount;
    }

    public struct BoostPowerArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int Frames;
        public global::Bond.Lego.SayShape Shape;
    }

    public struct StunArgs
    {
        public global::Needle.Tools.Utf8Text32 Target;
        public int Ticks;
    }

    public struct PlayTlArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int Frames;
    }

    public struct PlaceAuraArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int X;
        public int Y;
    }

    public struct PlayMotionArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int Frames;
    }

    public struct RevokePowerArgs
    {
        public global::Bond.Lego.SayWho Who;
    }

    public struct UndoArgs
    {
    }

    public struct RevokeAllArgs
    {
    }

    public struct StopTlArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
    }

    public struct StopMotionArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
    }

    public struct RemoveAuraArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
    }

    public struct MoveAuraArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int X;
        public int Y;
    }

    public struct SetAuraGainArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
    }

    public struct LaunchArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Impulse;
    }

    public struct ShoveArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Impulse;
    }

    public struct PhaseArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int Frames;
    }

    public struct SlowTimeArgs
    {
        public int Permille;
        public int Frames;
    }

    public struct TeleportArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Anchor;
    }

    public struct PauseTlArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int Frames;
    }

    public struct ResumeTlArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
    }

    public struct ReverseTlArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int Frames;
    }

    public struct SeekTlArgs
    {
        public global::Bond.Lego.SayWho Who;
        public int Amount;
        public int Frame;
    }

    public struct BondGeneratedCommand
    {
        public BondGeneratedCommandKind Kind;
        public uint Presence;
        public HitArgs Hit;
        public HealArgs Heal;
        public FireHitArgs FireHit;
        public BoostPowerArgs BoostPower;
        public StunArgs Stun;
        public PlayTlArgs PlayTl;
        public PlaceAuraArgs PlaceAura;
        public PlayMotionArgs PlayMotion;
        public RevokePowerArgs RevokePower;
        public UndoArgs Undo;
        public RevokeAllArgs RevokeAll;
        public StopTlArgs StopTl;
        public StopMotionArgs StopMotion;
        public RemoveAuraArgs RemoveAura;
        public MoveAuraArgs MoveAura;
        public SetAuraGainArgs SetAuraGain;
        public LaunchArgs Launch;
        public ShoveArgs Shove;
        public PhaseArgs Phase;
        public SlowTimeArgs SlowTime;
        public TeleportArgs Teleport;
        public PauseTlArgs PauseTl;
        public ResumeTlArgs ResumeTl;
        public ReverseTlArgs ReverseTl;
        public SeekTlArgs SeekTl;
    }

    public struct BondGeneratedSink : global::Needle.Tools.ICallSink<BondGeneratedCommand>
    {
        public BondGeneratedCommand Command;
        public int CallCount { get; private set; }
        int _tool;
        int _property;
        global::Needle.Tools.Utf8Text64 _number;
        bool _numberOverflow;
        int _scalar;
        bool _ready;
        bool _textOverflow;
        int _textPending;

        public bool TryTakeCall(out BondGeneratedCommand command)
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
            _textOverflow = false;
            _textPending = 0;
            if ((uint)tool < 25u)
                Command.Kind = (BondGeneratedCommandKind)(tool + 1);
        }

        public void PropertySelected(int property)
        {
            _property = property;
            _number.Length = 0;
            _numberOverflow = false;
            _scalar = 0;
            _textOverflow = false;
            _textPending = 0;
        }

        public void StringByte(byte value)
        {
            switch (_tool)
            {
                case 0:
                    switch (_property)
                    {
                        case 0:
                            AppendText(ref Command.Hit.Target, value);
                            break;
                    }
                    break;
                case 1:
                    switch (_property)
                    {
                        case 0:
                            AppendText(ref Command.Heal.Target, value);
                            break;
                    }
                    break;
                case 2:
                    switch (_property)
                    {
                        case 0:
                            AppendText(ref Command.FireHit.Target, value);
                            break;
                    }
                    break;
                case 4:
                    switch (_property)
                    {
                        case 0:
                            AppendText(ref Command.Stun.Target, value);
                            break;
                    }
                    break;
            }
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
                            if (_textOverflow && _textPending > 0)
                            {
                                var buffer = Command.Hit.Target.Buffer;
                                var length = Command.Hit.Target.Length;
                                while (length > 0 && (buffer[length - 1] & 0xC0) == 0x80) length--;
                                if (length > 0 && buffer[length - 1] >= 0x80) length--;
                                Command.Hit.Target.Length = length;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number0_1, out int used0_1) && used0_1 == _number.Length)
                            {
                                Command.Hit.Amount = number0_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 1:
                    switch (_property)
                    {
                        case 0:
                        {
                            if (_textOverflow && _textPending > 0)
                            {
                                var buffer = Command.Heal.Target.Buffer;
                                var length = Command.Heal.Target.Length;
                                while (length > 0 && (buffer[length - 1] & 0xC0) == 0x80) length--;
                                if (length > 0 && buffer[length - 1] >= 0x80) length--;
                                Command.Heal.Target.Length = length;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number1_1, out int used1_1) && used1_1 == _number.Length)
                            {
                                Command.Heal.Amount = number1_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 2:
                    switch (_property)
                    {
                        case 0:
                        {
                            if (_textOverflow && _textPending > 0)
                            {
                                var buffer = Command.FireHit.Target.Buffer;
                                var length = Command.FireHit.Target.Length;
                                while (length > 0 && (buffer[length - 1] & 0xC0) == 0x80) length--;
                                if (length > 0 && buffer[length - 1] >= 0x80) length--;
                                Command.FireHit.Target.Length = length;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number2_1, out int used2_1) && used2_1 == _number.Length)
                            {
                                Command.FireHit.Amount = number2_1;
                                Command.Presence |= 0x2u;
                            }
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
                                case 0: Command.BoostPower.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.BoostPower.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.BoostPower.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.BoostPower.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.BoostPower.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.BoostPower.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.BoostPower.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number3_1, out int used3_1) && used3_1 == _number.Length)
                            {
                                Command.BoostPower.Amount = number3_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number3_2, out int used3_2) && used3_2 == _number.Length)
                            {
                                Command.BoostPower.Frames = number3_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                        case 3:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.BoostPower.Shape = global::Bond.Lego.SayShape.Added; break;
                                case 1: Command.BoostPower.Shape = global::Bond.Lego.SayShape.Additive; break;
                                case 2: Command.BoostPower.Shape = global::Bond.Lego.SayShape.Multi; break;
                                case 3: Command.BoostPower.Shape = global::Bond.Lego.SayShape.Cap; break;
                            }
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
                            if (_textOverflow && _textPending > 0)
                            {
                                var buffer = Command.Stun.Target.Buffer;
                                var length = Command.Stun.Target.Length;
                                while (length > 0 && (buffer[length - 1] & 0xC0) == 0x80) length--;
                                if (length > 0 && buffer[length - 1] >= 0x80) length--;
                                Command.Stun.Target.Length = length;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number4_1, out int used4_1) && used4_1 == _number.Length)
                            {
                                Command.Stun.Ticks = number4_1;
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
                                case 0: Command.PlayTl.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.PlayTl.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.PlayTl.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.PlayTl.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.PlayTl.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.PlayTl.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.PlayTl.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number5_1, out int used5_1) && used5_1 == _number.Length)
                            {
                                Command.PlayTl.Amount = number5_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number5_2, out int used5_2) && used5_2 == _number.Length)
                            {
                                Command.PlayTl.Frames = number5_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                    }
                    break;
                case 6:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.PlaceAura.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.PlaceAura.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.PlaceAura.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.PlaceAura.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.PlaceAura.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.PlaceAura.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.PlaceAura.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number6_1, out int used6_1) && used6_1 == _number.Length)
                            {
                                Command.PlaceAura.Amount = number6_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number6_2, out int used6_2) && used6_2 == _number.Length)
                            {
                                Command.PlaceAura.X = number6_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                        case 3:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number6_3, out int used6_3) && used6_3 == _number.Length)
                            {
                                Command.PlaceAura.Y = number6_3;
                                Command.Presence |= 0x8u;
                            }
                            break;
                        }
                    }
                    break;
                case 7:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.PlayMotion.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.PlayMotion.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.PlayMotion.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.PlayMotion.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.PlayMotion.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.PlayMotion.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.PlayMotion.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number7_1, out int used7_1) && used7_1 == _number.Length)
                            {
                                Command.PlayMotion.Amount = number7_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number7_2, out int used7_2) && used7_2 == _number.Length)
                            {
                                Command.PlayMotion.Frames = number7_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                    }
                    break;
                case 8:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RevokePower.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.RevokePower.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.RevokePower.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.RevokePower.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.RevokePower.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.RevokePower.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.RevokePower.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                    }
                    break;
                case 11:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.StopTl.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.StopTl.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.StopTl.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.StopTl.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.StopTl.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.StopTl.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.StopTl.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number11_1, out int used11_1) && used11_1 == _number.Length)
                            {
                                Command.StopTl.Amount = number11_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 12:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.StopMotion.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.StopMotion.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.StopMotion.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.StopMotion.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.StopMotion.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.StopMotion.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.StopMotion.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number12_1, out int used12_1) && used12_1 == _number.Length)
                            {
                                Command.StopMotion.Amount = number12_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 13:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.RemoveAura.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.RemoveAura.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.RemoveAura.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.RemoveAura.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.RemoveAura.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.RemoveAura.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.RemoveAura.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number13_1, out int used13_1) && used13_1 == _number.Length)
                            {
                                Command.RemoveAura.Amount = number13_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 14:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.MoveAura.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.MoveAura.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.MoveAura.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.MoveAura.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.MoveAura.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.MoveAura.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.MoveAura.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number14_1, out int used14_1) && used14_1 == _number.Length)
                            {
                                Command.MoveAura.Amount = number14_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number14_2, out int used14_2) && used14_2 == _number.Length)
                            {
                                Command.MoveAura.X = number14_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                        case 3:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number14_3, out int used14_3) && used14_3 == _number.Length)
                            {
                                Command.MoveAura.Y = number14_3;
                                Command.Presence |= 0x8u;
                            }
                            break;
                        }
                    }
                    break;
                case 15:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.SetAuraGain.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.SetAuraGain.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.SetAuraGain.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.SetAuraGain.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.SetAuraGain.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.SetAuraGain.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.SetAuraGain.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number15_1, out int used15_1) && used15_1 == _number.Length)
                            {
                                Command.SetAuraGain.Amount = number15_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 16:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.Launch.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.Launch.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.Launch.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.Launch.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.Launch.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.Launch.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.Launch.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number16_1, out int used16_1) && used16_1 == _number.Length)
                            {
                                Command.Launch.Impulse = number16_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 17:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.Shove.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.Shove.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.Shove.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.Shove.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.Shove.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.Shove.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.Shove.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number17_1, out int used17_1) && used17_1 == _number.Length)
                            {
                                Command.Shove.Impulse = number17_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 18:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.Phase.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.Phase.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.Phase.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.Phase.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.Phase.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.Phase.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.Phase.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number18_1, out int used18_1) && used18_1 == _number.Length)
                            {
                                Command.Phase.Amount = number18_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number18_2, out int used18_2) && used18_2 == _number.Length)
                            {
                                Command.Phase.Frames = number18_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                    }
                    break;
                case 19:
                    switch (_property)
                    {
                        case 0:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number19_0, out int used19_0) && used19_0 == _number.Length)
                            {
                                Command.SlowTime.Permille = number19_0;
                                Command.Presence |= 0x1u;
                            }
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number19_1, out int used19_1) && used19_1 == _number.Length)
                            {
                                Command.SlowTime.Frames = number19_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 20:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.Teleport.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.Teleport.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.Teleport.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.Teleport.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.Teleport.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.Teleport.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.Teleport.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number20_1, out int used20_1) && used20_1 == _number.Length)
                            {
                                Command.Teleport.Anchor = number20_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 21:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.PauseTl.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.PauseTl.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.PauseTl.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.PauseTl.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.PauseTl.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.PauseTl.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.PauseTl.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number21_1, out int used21_1) && used21_1 == _number.Length)
                            {
                                Command.PauseTl.Amount = number21_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number21_2, out int used21_2) && used21_2 == _number.Length)
                            {
                                Command.PauseTl.Frames = number21_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                    }
                    break;
                case 22:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.ResumeTl.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.ResumeTl.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.ResumeTl.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.ResumeTl.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.ResumeTl.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.ResumeTl.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.ResumeTl.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number22_1, out int used22_1) && used22_1 == _number.Length)
                            {
                                Command.ResumeTl.Amount = number22_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                    }
                    break;
                case 23:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.ReverseTl.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.ReverseTl.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.ReverseTl.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.ReverseTl.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.ReverseTl.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.ReverseTl.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.ReverseTl.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number23_1, out int used23_1) && used23_1 == _number.Length)
                            {
                                Command.ReverseTl.Amount = number23_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number23_2, out int used23_2) && used23_2 == _number.Length)
                            {
                                Command.ReverseTl.Frames = number23_2;
                                Command.Presence |= 0x4u;
                            }
                            break;
                        }
                    }
                    break;
                case 24:
                    switch (_property)
                    {
                        case 0:
                        {
                            switch (_scalar)
                            {
                                case 0: Command.SeekTl.Who = global::Bond.Lego.SayWho.Me; break;
                                case 1: Command.SeekTl.Who = global::Bond.Lego.SayWho.MyTarget; break;
                                case 2: Command.SeekTl.Who = global::Bond.Lego.SayWho.Aimed; break;
                                case 3: Command.SeekTl.Who = global::Bond.Lego.SayWho.LastAttacker; break;
                                case 4: Command.SeekTl.Who = global::Bond.Lego.SayWho.Selection; break;
                                case 5: Command.SeekTl.Who = global::Bond.Lego.SayWho.Named; break;
                                case 6: Command.SeekTl.Who = global::Bond.Lego.SayWho.Set; break;
                            }
                            Command.Presence |= 0x1u;
                            break;
                        }
                        case 1:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number24_1, out int used24_1) && used24_1 == _number.Length)
                            {
                                Command.SeekTl.Amount = number24_1;
                                Command.Presence |= 0x2u;
                            }
                            break;
                        }
                        case 2:
                        {
                            if (!_numberOverflow && System.Buffers.Text.Utf8Parser.TryParse(_number.Span, out int number24_2, out int used24_2) && used24_2 == _number.Length)
                            {
                                Command.SeekTl.Frame = number24_2;
                                Command.Presence |= 0x4u;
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

        void AppendText(ref global::Needle.Tools.Utf8Text32 slot, byte value)
        {
            if (slot.Length >= global::Needle.Tools.Utf8Text32.Capacity) { _textOverflow = true; return; }
            if (value < 0x80) _textPending = 0;
            else if (value < 0xC0) { if (_textPending > 0) _textPending--; }
            else if (value < 0xE0) _textPending = 1;
            else if (value < 0xF0) _textPending = 2;
            else _textPending = 3;
            slot.Buffer[slot.Length++] = value;
        }

    }

    public static class BondGeneratedCommands
    {
        public const int ToolCount = 25;

        static readonly byte[] SchemaBytes = new byte[] { 91, 123, 34, 110, 97, 109, 101, 34, 58, 34, 104, 105, 116, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 101, 97, 108, 32, 112, 104, 121, 115, 105, 99, 97, 108, 32, 100, 97, 109, 97, 103, 101, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 116, 97, 114, 103, 101, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 109, 101, 44, 32, 109, 121, 95, 116, 97, 114, 103, 101, 116, 44, 32, 97, 105, 109, 101, 100, 44, 32, 115, 101, 116, 44, 32, 111, 114, 32, 97, 32, 117, 110, 105, 116, 39, 115, 32, 110, 97, 109, 101, 34, 44, 34, 109, 97, 120, 76, 101, 110, 103, 116, 104, 34, 58, 51, 50, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 104, 101, 97, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 82, 101, 115, 116, 111, 114, 101, 32, 104, 101, 97, 108, 116, 104, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 116, 97, 114, 103, 101, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 109, 101, 44, 32, 109, 121, 95, 116, 97, 114, 103, 101, 116, 44, 32, 115, 101, 116, 44, 32, 111, 114, 32, 97, 32, 117, 110, 105, 116, 39, 115, 32, 110, 97, 109, 101, 34, 44, 34, 109, 97, 120, 76, 101, 110, 103, 116, 104, 34, 58, 51, 50, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 102, 105, 114, 101, 95, 104, 105, 116, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 101, 97, 108, 32, 102, 105, 114, 101, 32, 100, 97, 109, 97, 103, 101, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 116, 97, 114, 103, 101, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 109, 101, 44, 32, 109, 121, 95, 116, 97, 114, 103, 101, 116, 44, 32, 111, 114, 32, 97, 32, 117, 110, 105, 116, 39, 115, 32, 110, 97, 109, 101, 34, 44, 34, 109, 97, 120, 76, 101, 110, 103, 116, 104, 34, 58, 51, 50, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 98, 111, 111, 115, 116, 95, 112, 111, 119, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 71, 114, 97, 110, 116, 32, 116, 101, 109, 112, 111, 114, 97, 114, 121, 32, 112, 111, 119, 101, 114, 32, 115, 116, 97, 116, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 32, 40, 48, 32, 102, 111, 114, 32, 112, 101, 114, 109, 97, 110, 101, 110, 116, 41, 34, 125, 44, 34, 115, 104, 97, 112, 101, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 111, 100, 105, 102, 105, 101, 114, 32, 115, 116, 97, 99, 107, 105, 110, 103, 32, 115, 104, 97, 112, 101, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 97, 100, 100, 101, 100, 34, 44, 34, 97, 100, 100, 105, 116, 105, 118, 101, 34, 44, 34, 109, 117, 108, 116, 105, 34, 44, 34, 99, 97, 112, 34, 93, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 115, 116, 117, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 65, 112, 112, 108, 121, 32, 115, 116, 117, 110, 32, 116, 105, 99, 107, 115, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 116, 97, 114, 103, 101, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 44, 32, 111, 114, 32, 97, 32, 117, 110, 105, 116, 39, 115, 32, 110, 97, 109, 101, 34, 44, 34, 109, 97, 120, 76, 101, 110, 103, 116, 104, 34, 58, 51, 50, 125, 44, 34, 116, 105, 99, 107, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 44, 34, 114, 101, 113, 117, 105, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 116, 97, 114, 103, 101, 116, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 112, 108, 97, 121, 95, 116, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 80, 108, 97, 121, 32, 97, 32, 116, 108, 32, 116, 105, 109, 101, 108, 105, 110, 101, 32, 116, 111, 32, 105, 116, 115, 32, 101, 110, 100, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 32, 40, 48, 32, 102, 111, 114, 32, 112, 101, 114, 109, 97, 110, 101, 110, 116, 41, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 112, 108, 97, 99, 101, 95, 97, 117, 114, 97, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 80, 108, 97, 99, 101, 32, 97, 32, 71, 105, 32, 105, 110, 102, 108, 117, 101, 110, 99, 101, 32, 115, 116, 97, 109, 112, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 120, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 71, 114, 105, 100, 47, 119, 111, 114, 108, 100, 32, 88, 32, 99, 111, 111, 114, 100, 105, 110, 97, 116, 101, 34, 125, 44, 34, 121, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 71, 114, 105, 100, 47, 119, 111, 114, 108, 100, 32, 89, 32, 99, 111, 111, 114, 100, 105, 110, 97, 116, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 112, 108, 97, 121, 95, 109, 111, 116, 105, 111, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 80, 108, 97, 121, 32, 97, 110, 32, 83, 65, 46, 65, 110, 105, 109, 97, 116, 105, 111, 110, 32, 99, 108, 105, 112, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 32, 40, 48, 32, 102, 111, 114, 32, 112, 101, 114, 109, 97, 110, 101, 110, 116, 41, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 101, 118, 111, 107, 101, 95, 112, 111, 119, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 82, 101, 118, 111, 107, 101, 32, 112, 111, 119, 101, 114, 32, 98, 117, 102, 102, 115, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 117, 110, 100, 111, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 85, 110, 100, 111, 32, 108, 97, 115, 116, 32, 99, 111, 109, 109, 97, 110, 100, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 101, 118, 111, 107, 101, 95, 97, 108, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 82, 101, 118, 111, 107, 101, 32, 97, 108, 108, 32, 103, 114, 97, 110, 116, 115, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 115, 116, 111, 112, 95, 116, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 116, 111, 112, 32, 97, 32, 116, 108, 32, 116, 105, 109, 101, 108, 105, 110, 101, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 115, 116, 111, 112, 95, 109, 111, 116, 105, 111, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 83, 116, 111, 112, 32, 97, 110, 32, 83, 65, 46, 65, 110, 105, 109, 97, 116, 105, 111, 110, 32, 99, 108, 105, 112, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 101, 109, 111, 118, 101, 95, 97, 117, 114, 97, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 82, 101, 109, 111, 118, 101, 32, 97, 32, 112, 108, 97, 99, 101, 100, 32, 71, 105, 32, 97, 117, 114, 97, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 109, 111, 118, 101, 95, 97, 117, 114, 97, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 111, 118, 101, 32, 97, 32, 112, 108, 97, 99, 101, 100, 32, 71, 105, 32, 97, 117, 114, 97, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 120, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 71, 114, 105, 100, 47, 119, 111, 114, 108, 100, 32, 88, 32, 99, 111, 111, 114, 100, 105, 110, 97, 116, 101, 34, 125, 44, 34, 121, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 71, 114, 105, 100, 47, 119, 111, 114, 108, 100, 32, 89, 32, 99, 111, 111, 114, 100, 105, 110, 97, 116, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 115, 101, 116, 95, 97, 117, 114, 97, 95, 103, 97, 105, 110, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 67, 104, 97, 110, 103, 101, 32, 97, 32, 112, 108, 97, 99, 101, 100, 32, 71, 105, 32, 97, 117, 114, 97, 39, 115, 32, 115, 116, 114, 101, 110, 103, 116, 104, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 108, 97, 117, 110, 99, 104, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 80, 117, 115, 104, 32, 97, 32, 117, 110, 105, 116, 32, 117, 112, 32, 119, 105, 116, 104, 32, 97, 32, 112, 121, 32, 105, 109, 112, 117, 108, 115, 101, 44, 32, 105, 110, 32, 116, 104, 111, 117, 115, 97, 110, 100, 116, 104, 115, 32, 111, 102, 32, 97, 32, 110, 101, 119, 116, 111, 110, 45, 115, 101, 99, 111, 110, 100, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 105, 109, 112, 117, 108, 115, 101, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 115, 104, 111, 118, 101, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 80, 117, 115, 104, 32, 97, 32, 117, 110, 105, 116, 32, 97, 108, 111, 110, 103, 32, 120, 32, 119, 105, 116, 104, 32, 97, 32, 112, 121, 32, 105, 109, 112, 117, 108, 115, 101, 44, 32, 105, 110, 32, 116, 104, 111, 117, 115, 97, 110, 100, 116, 104, 115, 32, 111, 102, 32, 97, 32, 110, 101, 119, 116, 111, 110, 45, 115, 101, 99, 111, 110, 100, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 105, 109, 112, 117, 108, 115, 101, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 112, 104, 97, 115, 101, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 76, 101, 116, 32, 97, 32, 117, 110, 105, 116, 32, 112, 97, 115, 115, 32, 116, 104, 114, 111, 117, 103, 104, 32, 101, 118, 101, 114, 121, 32, 112, 121, 32, 98, 111, 100, 121, 32, 102, 111, 114, 32, 97, 32, 119, 104, 105, 108, 101, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 32, 40, 48, 32, 102, 111, 114, 32, 112, 101, 114, 109, 97, 110, 101, 110, 116, 41, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 115, 108, 111, 119, 95, 116, 105, 109, 101, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 82, 117, 110, 32, 112, 121, 32, 112, 104, 121, 115, 105, 99, 115, 32, 97, 116, 32, 116, 104, 105, 115, 32, 109, 97, 110, 121, 32, 116, 104, 111, 117, 115, 97, 110, 100, 116, 104, 115, 32, 111, 102, 32, 110, 111, 114, 109, 97, 108, 32, 115, 112, 101, 101, 100, 32, 102, 111, 114, 32, 97, 32, 119, 104, 105, 108, 101, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 112, 101, 114, 109, 105, 108, 108, 101, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 32, 40, 48, 32, 102, 111, 114, 32, 112, 101, 114, 109, 97, 110, 101, 110, 116, 41, 34, 125, 125, 125, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 116, 101, 108, 101, 112, 111, 114, 116, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 111, 118, 101, 32, 97, 32, 117, 110, 105, 116, 32, 116, 111, 32, 97, 32, 112, 121, 32, 116, 101, 108, 101, 112, 111, 114, 116, 32, 97, 110, 99, 104, 111, 114, 32, 97, 110, 100, 32, 115, 116, 111, 112, 32, 105, 116, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 110, 99, 104, 111, 114, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 112, 97, 117, 115, 101, 95, 116, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 72, 111, 108, 100, 32, 97, 32, 116, 108, 32, 116, 105, 109, 101, 108, 105, 110, 101, 32, 119, 104, 101, 114, 101, 32, 105, 116, 32, 105, 115, 44, 32, 102, 111, 114, 32, 97, 32, 119, 104, 105, 108, 101, 32, 111, 114, 32, 117, 110, 116, 105, 108, 32, 114, 101, 115, 117, 109, 101, 95, 116, 108, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 32, 40, 48, 32, 102, 111, 114, 32, 112, 101, 114, 109, 97, 110, 101, 110, 116, 41, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 101, 115, 117, 109, 101, 95, 116, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 76, 101, 116, 32, 97, 32, 104, 101, 108, 100, 32, 116, 108, 32, 116, 105, 109, 101, 108, 105, 110, 101, 32, 112, 108, 97, 121, 32, 111, 110, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 114, 101, 118, 101, 114, 115, 101, 95, 116, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 80, 108, 97, 121, 32, 97, 32, 116, 108, 32, 116, 105, 109, 101, 108, 105, 110, 101, 32, 98, 97, 99, 107, 119, 97, 114, 100, 115, 32, 102, 114, 111, 109, 32, 119, 104, 101, 114, 101, 32, 105, 116, 32, 105, 115, 44, 32, 102, 111, 114, 32, 97, 32, 119, 104, 105, 108, 101, 32, 111, 114, 32, 102, 111, 114, 32, 103, 111, 111, 100, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 68, 117, 114, 97, 116, 105, 111, 110, 32, 105, 110, 32, 102, 114, 97, 109, 101, 115, 32, 40, 48, 32, 102, 111, 114, 32, 112, 101, 114, 109, 97, 110, 101, 110, 116, 41, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 44, 123, 34, 110, 97, 109, 101, 34, 58, 34, 115, 101, 101, 107, 95, 116, 108, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 74, 117, 109, 112, 32, 97, 32, 116, 108, 32, 116, 105, 109, 101, 108, 105, 110, 101, 32, 116, 111, 32, 97, 32, 102, 114, 97, 109, 101, 32, 97, 110, 100, 32, 99, 97, 114, 114, 121, 32, 111, 110, 32, 102, 114, 111, 109, 32, 116, 104, 101, 114, 101, 34, 44, 34, 112, 97, 114, 97, 109, 101, 116, 101, 114, 115, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 111, 98, 106, 101, 99, 116, 34, 44, 34, 112, 114, 111, 112, 101, 114, 116, 105, 101, 115, 34, 58, 123, 34, 119, 104, 111, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 115, 116, 114, 105, 110, 103, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 87, 104, 111, 32, 116, 104, 105, 115, 32, 116, 97, 114, 103, 101, 116, 115, 34, 44, 34, 101, 110, 117, 109, 34, 58, 91, 34, 109, 101, 34, 44, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 44, 34, 97, 105, 109, 101, 100, 34, 44, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 44, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 44, 34, 110, 97, 109, 101, 100, 34, 44, 34, 115, 101, 116, 34, 93, 125, 44, 34, 97, 109, 111, 117, 110, 116, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 77, 97, 103, 110, 105, 116, 117, 100, 101, 34, 125, 44, 34, 102, 114, 97, 109, 101, 34, 58, 123, 34, 116, 121, 112, 101, 34, 58, 34, 105, 110, 116, 101, 103, 101, 114, 34, 44, 34, 100, 101, 115, 99, 114, 105, 112, 116, 105, 111, 110, 34, 58, 34, 70, 114, 97, 109, 101, 34, 125, 125, 125, 44, 34, 105, 110, 102, 101, 114, 114, 101, 100, 34, 58, 91, 34, 119, 104, 111, 34, 93, 125, 93 };
        public static System.ReadOnlySpan<byte> Schema => SchemaBytes;

        static readonly int[] NodeTable = new int[] { 0, 0, 0, 0, 0, 0, 0, 0, 1, -1, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 6, 0, 0, -1, 0, 0, 0, 0, 7, 0, 0, 0, 1, 0, 0, 0, 11, 0, 0, 0, 0, 0, 0, 0, 10, 25, 0, 0, 0, 0, 0, 0, 1, 32, 0, 0, 0, 0, 0, 0, 7, 2, 0, 1, 0, 0, 0, 0, 1, 32, 0, 0, 0, 0, 0, 0, 7, 2, 2, 1, 0, 0, 0, 0, 1, 32, 0, 0, 0, 0, 0, 0, 7, 2, 4, 1, 0, 0, 0, 0, 8, 7, 0, 0, 0, 0, 0, 0, 8, 4, 7, 0, 0, 0, 0, 0, 7, 4, 6, 0, 0, 0, 0, 0, 1, 32, 0, 0, 0, 0, 0, 0, 7, 2, 10, 1, 0, 0, 0, 0, 8, 7, 11, 0, 0, 0, 0, 0, 7, 3, 12, 0, 0, 0, 0, 0, 8, 7, 18, 0, 0, 0, 0, 0, 7, 4, 15, 0, 0, 0, 0, 0, 8, 7, 25, 0, 0, 0, 0, 0, 7, 3, 19, 0, 0, 0, 0, 0, 8, 7, 32, 0, 0, 0, 0, 0, 7, 1, 22, 0, 0, 0, 0, 0, 7, 0, 23, 0, 0, 0, 0, 0, 7, 0, 23, 0, 0, 0, 0, 0, 8, 7, 39, 0, 0, 0, 0, 0, 7, 2, 23, 0, 0, 0, 0, 0, 8, 7, 46, 0, 0, 0, 0, 0, 7, 2, 25, 0, 0, 0, 0, 0, 8, 7, 53, 0, 0, 0, 0, 0, 7, 2, 27, 0, 0, 0, 0, 0, 8, 7, 60, 0, 0, 0, 0, 0, 7, 4, 29, 0, 0, 0, 0, 0, 8, 7, 67, 0, 0, 0, 0, 0, 7, 2, 33, 0, 0, 0, 0, 0, 8, 7, 74, 0, 0, 0, 0, 0, 7, 2, 35, 0, 0, 0, 0, 0, 8, 7, 81, 0, 0, 0, 0, 0, 7, 2, 37, 0, 0, 0, 0, 0, 8, 7, 88, 0, 0, 0, 0, 0, 7, 3, 39, 0, 0, 0, 0, 0, 7, 2, 42, 0, 0, 0, 0, 0, 8, 7, 95, 0, 0, 0, 0, 0, 7, 2, 44, 0, 0, 0, 0, 0, 8, 7, 102, 0, 0, 0, 0, 0, 7, 3, 46, 0, 0, 0, 0, 0, 8, 7, 109, 0, 0, 0, 0, 0, 7, 2, 49, 0, 0, 0, 0, 0, 8, 7, 116, 0, 0, 0, 0, 0, 7, 3, 51, 0, 0, 0, 0, 0, 8, 7, 123, 0, 0, 0, 0, 0, 7, 3, 54, 0, 0, 0, 0, 0 };
        static readonly int[] PropertyTable = new int[] { 0, 6, 10, 0, 6, 6, 2, 0, 12, 6, 12, 0, 18, 6, 2, 0, 24, 6, 14, 0, 30, 6, 2, 0, 125, 3, 16, 0, 128, 6, 2, 0, 134, 6, 2, 0, 140, 5, 17, 0, 145, 6, 19, 0, 151, 5, 2, 0, 216, 3, 21, 0, 219, 6, 2, 0, 225, 6, 2, 0, 291, 3, 23, 0, 294, 6, 2, 0, 300, 1, 2, 0, 301, 1, 2, 0, 362, 3, 25, 0, 365, 6, 2, 0, 371, 6, 2, 0, 437, 3, 27, 0, 500, 3, 31, 0, 503, 6, 2, 0, 569, 3, 33, 0, 572, 6, 2, 0, 638, 3, 35, 0, 641, 6, 2, 0, 707, 3, 37, 0, 710, 6, 2, 0, 716, 1, 2, 0, 717, 1, 2, 0, 778, 3, 39, 0, 781, 6, 2, 0, 847, 3, 41, 0, 850, 7, 2, 0, 917, 3, 43, 0, 920, 7, 2, 0, 987, 3, 45, 0, 990, 6, 2, 0, 996, 6, 2, 0, 1002, 8, 2, 0, 1010, 6, 2, 0, 1076, 3, 48, 0, 1079, 6, 2, 0, 1145, 3, 50, 0, 1148, 6, 2, 0, 1154, 6, 2, 0, 1220, 3, 52, 0, 1223, 6, 2, 0, 1289, 3, 54, 0, 1292, 6, 2, 0, 1298, 6, 2, 0, 1364, 3, 56, 0, 1367, 6, 2, 0, 1373, 5, 2, 0 };
        static readonly int[] LiteralTable = new int[] { 36, 4, 40, 11, 51, 7, 58, 15, 73, 11, 84, 7, 91, 5, 96, 7, 103, 10, 113, 7, 120, 5, 156, 4, 160, 11, 171, 7, 178, 15, 193, 11, 204, 7, 211, 5, 231, 4, 235, 11, 246, 7, 253, 15, 268, 11, 279, 7, 286, 5, 302, 4, 306, 11, 317, 7, 324, 15, 339, 11, 350, 7, 357, 5, 377, 4, 381, 11, 392, 7, 399, 15, 414, 11, 425, 7, 432, 5, 440, 4, 444, 11, 455, 7, 462, 15, 477, 11, 488, 7, 495, 5, 509, 4, 513, 11, 524, 7, 531, 15, 546, 11, 557, 7, 564, 5, 578, 4, 582, 11, 593, 7, 600, 15, 615, 11, 626, 7, 633, 5, 647, 4, 651, 11, 662, 7, 669, 15, 684, 11, 695, 7, 702, 5, 718, 4, 722, 11, 733, 7, 740, 15, 755, 11, 766, 7, 773, 5, 787, 4, 791, 11, 802, 7, 809, 15, 824, 11, 835, 7, 842, 5, 857, 4, 861, 11, 872, 7, 879, 15, 894, 11, 905, 7, 912, 5, 927, 4, 931, 11, 942, 7, 949, 15, 964, 11, 975, 7, 982, 5, 1016, 4, 1020, 11, 1031, 7, 1038, 15, 1053, 11, 1064, 7, 1071, 5, 1085, 4, 1089, 11, 1100, 7, 1107, 15, 1122, 11, 1133, 7, 1140, 5, 1160, 4, 1164, 11, 1175, 7, 1182, 15, 1197, 11, 1208, 7, 1215, 5, 1229, 4, 1233, 11, 1244, 7, 1251, 15, 1266, 11, 1277, 7, 1284, 5, 1304, 4, 1308, 11, 1319, 7, 1326, 15, 1341, 11, 1352, 7, 1359, 5 };
        static readonly int[] UnionTable = System.Array.Empty<int>();
        static readonly int[] ToolTable = new int[] { 1378, 3, 11, 0, 1381, 4, 13, 0, 1385, 8, 15, 0, 1393, 11, 18, 0, 1404, 4, 20, 0, 1408, 7, 22, 0, 1415, 10, 24, 0, 1425, 11, 26, 0, 1436, 12, 28, 0, 1448, 4, 29, 0, 1452, 10, 30, 0, 1462, 7, 32, 0, 1469, 11, 34, 0, 1480, 11, 36, 0, 1491, 9, 38, 0, 1500, 13, 40, 0, 1513, 6, 42, 0, 1519, 5, 44, 0, 1524, 5, 46, 0, 1529, 9, 47, 0, 1538, 8, 49, 0, 1546, 8, 51, 0, 1554, 9, 53, 0, 1563, 10, 55, 0, 1573, 7, 57, 0 };
        static readonly byte[] ByteTable = new byte[] { 116, 97, 114, 103, 101, 116, 97, 109, 111, 117, 110, 116, 116, 97, 114, 103, 101, 116, 97, 109, 111, 117, 110, 116, 116, 97, 114, 103, 101, 116, 97, 109, 111, 117, 110, 116, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 34, 97, 100, 100, 101, 100, 34, 34, 97, 100, 100, 105, 116, 105, 118, 101, 34, 34, 109, 117, 108, 116, 105, 34, 34, 99, 97, 112, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 115, 115, 104, 97, 112, 101, 116, 97, 114, 103, 101, 116, 116, 105, 99, 107, 115, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 115, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 120, 121, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 115, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 120, 121, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 105, 109, 112, 117, 108, 115, 101, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 105, 109, 112, 117, 108, 115, 101, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 115, 112, 101, 114, 109, 105, 108, 108, 101, 102, 114, 97, 109, 101, 115, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 110, 99, 104, 111, 114, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 115, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 115, 34, 109, 101, 34, 34, 109, 121, 95, 116, 97, 114, 103, 101, 116, 34, 34, 97, 105, 109, 101, 100, 34, 34, 108, 97, 115, 116, 95, 97, 116, 116, 97, 99, 107, 101, 114, 34, 34, 115, 101, 108, 101, 99, 116, 105, 111, 110, 34, 34, 110, 97, 109, 101, 100, 34, 34, 115, 101, 116, 34, 119, 104, 111, 97, 109, 111, 117, 110, 116, 102, 114, 97, 109, 101, 104, 105, 116, 104, 101, 97, 108, 102, 105, 114, 101, 95, 104, 105, 116, 98, 111, 111, 115, 116, 95, 112, 111, 119, 101, 114, 115, 116, 117, 110, 112, 108, 97, 121, 95, 116, 108, 112, 108, 97, 99, 101, 95, 97, 117, 114, 97, 112, 108, 97, 121, 95, 109, 111, 116, 105, 111, 110, 114, 101, 118, 111, 107, 101, 95, 112, 111, 119, 101, 114, 117, 110, 100, 111, 114, 101, 118, 111, 107, 101, 95, 97, 108, 108, 115, 116, 111, 112, 95, 116, 108, 115, 116, 111, 112, 95, 109, 111, 116, 105, 111, 110, 114, 101, 109, 111, 118, 101, 95, 97, 117, 114, 97, 109, 111, 118, 101, 95, 97, 117, 114, 97, 115, 101, 116, 95, 97, 117, 114, 97, 95, 103, 97, 105, 110, 108, 97, 117, 110, 99, 104, 115, 104, 111, 118, 101, 112, 104, 97, 115, 101, 115, 108, 111, 119, 95, 116, 105, 109, 101, 116, 101, 108, 101, 112, 111, 114, 116, 112, 97, 117, 115, 101, 95, 116, 108, 114, 101, 115, 117, 109, 101, 95, 116, 108, 114, 101, 118, 101, 114, 115, 101, 95, 116, 108, 115, 101, 101, 107, 95, 116, 108 };
        public const int GrammarRoot = 9;
        public const int GrammarToolCount = 25;
        public static System.ReadOnlySpan<int> GrammarNodes => NodeTable;
        public static System.ReadOnlySpan<int> GrammarProperties => PropertyTable;
        public static System.ReadOnlySpan<int> GrammarLiterals => LiteralTable;
        public static System.ReadOnlySpan<int> GrammarUnions => UnionTable;
        public static System.ReadOnlySpan<int> GrammarTools => ToolTable;
        public static System.ReadOnlySpan<byte> GrammarBytes => ByteTable;

        public static void Dispatch<THandler>(ref THandler handler, in BondGeneratedCommand command) where THandler : struct, global::Bond.Lego.IBondGeneratedCommands
        {
            switch (command.Kind)
            {
                case BondGeneratedCommandKind.Hit:
                    handler.Hit(command.Hit.Target, (command.Presence & 0x2u) != 0 ? command.Hit.Amount : 20);
                    break;
                case BondGeneratedCommandKind.Heal:
                    handler.Heal(command.Heal.Target, (command.Presence & 0x2u) != 0 ? command.Heal.Amount : 25);
                    break;
                case BondGeneratedCommandKind.FireHit:
                    handler.FireHit(command.FireHit.Target, (command.Presence & 0x2u) != 0 ? command.FireHit.Amount : 30);
                    break;
                case BondGeneratedCommandKind.BoostPower:
                    handler.BoostPower((command.Presence & 0x1u) != 0 ? command.BoostPower.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.BoostPower.Amount : 10, (command.Presence & 0x4u) != 0 ? command.BoostPower.Frames : 120, (command.Presence & 0x8u) != 0 ? command.BoostPower.Shape : global::Bond.Lego.SayShape.Added);
                    break;
                case BondGeneratedCommandKind.Stun:
                    handler.Stun(command.Stun.Target, (command.Presence & 0x2u) != 0 ? command.Stun.Ticks : 5);
                    break;
                case BondGeneratedCommandKind.PlayTl:
                    handler.PlayTl((command.Presence & 0x1u) != 0 ? command.PlayTl.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.PlayTl.Amount : 1, (command.Presence & 0x4u) != 0 ? command.PlayTl.Frames : 0);
                    break;
                case BondGeneratedCommandKind.PlaceAura:
                    handler.PlaceAura((command.Presence & 0x1u) != 0 ? command.PlaceAura.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.PlaceAura.Amount : 0, (command.Presence & 0x4u) != 0 ? command.PlaceAura.X : 0, (command.Presence & 0x8u) != 0 ? command.PlaceAura.Y : 0);
                    break;
                case BondGeneratedCommandKind.PlayMotion:
                    handler.PlayMotion((command.Presence & 0x1u) != 0 ? command.PlayMotion.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.PlayMotion.Amount : 0, (command.Presence & 0x4u) != 0 ? command.PlayMotion.Frames : 0);
                    break;
                case BondGeneratedCommandKind.RevokePower:
                    handler.RevokePower((command.Presence & 0x1u) != 0 ? command.RevokePower.Who : global::Bond.Lego.SayWho.MyTarget);
                    break;
                case BondGeneratedCommandKind.Undo:
                    handler.Undo();
                    break;
                case BondGeneratedCommandKind.RevokeAll:
                    handler.RevokeAll();
                    break;
                case BondGeneratedCommandKind.StopTl:
                    handler.StopTl((command.Presence & 0x1u) != 0 ? command.StopTl.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.StopTl.Amount : 1);
                    break;
                case BondGeneratedCommandKind.StopMotion:
                    handler.StopMotion((command.Presence & 0x1u) != 0 ? command.StopMotion.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.StopMotion.Amount : 0);
                    break;
                case BondGeneratedCommandKind.RemoveAura:
                    handler.RemoveAura((command.Presence & 0x1u) != 0 ? command.RemoveAura.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.RemoveAura.Amount : 0);
                    break;
                case BondGeneratedCommandKind.MoveAura:
                    handler.MoveAura((command.Presence & 0x1u) != 0 ? command.MoveAura.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.MoveAura.Amount : 0, (command.Presence & 0x4u) != 0 ? command.MoveAura.X : 0, (command.Presence & 0x8u) != 0 ? command.MoveAura.Y : 0);
                    break;
                case BondGeneratedCommandKind.SetAuraGain:
                    handler.SetAuraGain((command.Presence & 0x1u) != 0 ? command.SetAuraGain.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.SetAuraGain.Amount : 25);
                    break;
                case BondGeneratedCommandKind.Launch:
                    handler.Launch((command.Presence & 0x1u) != 0 ? command.Launch.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.Launch.Impulse : 5000);
                    break;
                case BondGeneratedCommandKind.Shove:
                    handler.Shove((command.Presence & 0x1u) != 0 ? command.Shove.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.Shove.Impulse : 3000);
                    break;
                case BondGeneratedCommandKind.Phase:
                    handler.Phase((command.Presence & 0x1u) != 0 ? command.Phase.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.Phase.Amount : 0, (command.Presence & 0x4u) != 0 ? command.Phase.Frames : 60);
                    break;
                case BondGeneratedCommandKind.SlowTime:
                    handler.SlowTime((command.Presence & 0x1u) != 0 ? command.SlowTime.Permille : 500, (command.Presence & 0x2u) != 0 ? command.SlowTime.Frames : 120);
                    break;
                case BondGeneratedCommandKind.Teleport:
                    handler.Teleport((command.Presence & 0x1u) != 0 ? command.Teleport.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.Teleport.Anchor : 0);
                    break;
                case BondGeneratedCommandKind.PauseTl:
                    handler.PauseTl((command.Presence & 0x1u) != 0 ? command.PauseTl.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.PauseTl.Amount : 1, (command.Presence & 0x4u) != 0 ? command.PauseTl.Frames : 0);
                    break;
                case BondGeneratedCommandKind.ResumeTl:
                    handler.ResumeTl((command.Presence & 0x1u) != 0 ? command.ResumeTl.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.ResumeTl.Amount : 1);
                    break;
                case BondGeneratedCommandKind.ReverseTl:
                    handler.ReverseTl((command.Presence & 0x1u) != 0 ? command.ReverseTl.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.ReverseTl.Amount : 1, (command.Presence & 0x4u) != 0 ? command.ReverseTl.Frames : 0);
                    break;
                case BondGeneratedCommandKind.SeekTl:
                    handler.SeekTl((command.Presence & 0x1u) != 0 ? command.SeekTl.Who : global::Bond.Lego.SayWho.MyTarget, (command.Presence & 0x2u) != 0 ? command.SeekTl.Amount : 1, (command.Presence & 0x4u) != 0 ? command.SeekTl.Frame : 0);
                    break;
            }
        }

        public static bool TryBind(in global::Needle.FunctionCall call, out BondGeneratedCommand command)
        {
            command = default;
            switch (call.Name)
            {
                case "hit":
                {
                    command.Kind = BondGeneratedCommandKind.Hit;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "target":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.Hit.Target.Set(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.Hit.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "heal":
                {
                    command.Kind = BondGeneratedCommandKind.Heal;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "target":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.Heal.Target.Set(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.Heal.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "fire_hit":
                {
                    command.Kind = BondGeneratedCommandKind.FireHit;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "target":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.FireHit.Target.Set(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.FireHit.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "boost_power":
                {
                    command.Kind = BondGeneratedCommandKind.BoostPower;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.BoostPower.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.BoostPower.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.BoostPower.Frames = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                                case "shape":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.BoostPower.Shape = Bond_Lego_SayShapeFrom(member.Value.Text);
                                        command.Presence |= 0x8u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "stun":
                {
                    command.Kind = BondGeneratedCommandKind.Stun;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "target":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.Stun.Target.Set(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "ticks":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.Stun.Ticks = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "play_tl":
                {
                    command.Kind = BondGeneratedCommandKind.PlayTl;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.PlayTl.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.PlayTl.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.PlayTl.Frames = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "place_aura":
                {
                    command.Kind = BondGeneratedCommandKind.PlaceAura;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.PlaceAura.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.PlaceAura.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "x":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.PlaceAura.X = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                                case "y":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n3))
                                    {
                                        command.PlaceAura.Y = n3;
                                        command.Presence |= 0x8u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "play_motion":
                {
                    command.Kind = BondGeneratedCommandKind.PlayMotion;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.PlayMotion.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.PlayMotion.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.PlayMotion.Frames = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "revoke_power":
                {
                    command.Kind = BondGeneratedCommandKind.RevokePower;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RevokePower.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "undo":
                {
                    command.Kind = BondGeneratedCommandKind.Undo;
                    return true;
                }
                case "revoke_all":
                {
                    command.Kind = BondGeneratedCommandKind.RevokeAll;
                    return true;
                }
                case "stop_tl":
                {
                    command.Kind = BondGeneratedCommandKind.StopTl;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.StopTl.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.StopTl.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "stop_motion":
                {
                    command.Kind = BondGeneratedCommandKind.StopMotion;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.StopMotion.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.StopMotion.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "remove_aura":
                {
                    command.Kind = BondGeneratedCommandKind.RemoveAura;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.RemoveAura.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.RemoveAura.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "move_aura":
                {
                    command.Kind = BondGeneratedCommandKind.MoveAura;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.MoveAura.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.MoveAura.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "x":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.MoveAura.X = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                                case "y":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n3))
                                    {
                                        command.MoveAura.Y = n3;
                                        command.Presence |= 0x8u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "set_aura_gain":
                {
                    command.Kind = BondGeneratedCommandKind.SetAuraGain;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.SetAuraGain.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.SetAuraGain.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "launch":
                {
                    command.Kind = BondGeneratedCommandKind.Launch;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.Launch.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "impulse":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.Launch.Impulse = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "shove":
                {
                    command.Kind = BondGeneratedCommandKind.Shove;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.Shove.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "impulse":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.Shove.Impulse = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "phase":
                {
                    command.Kind = BondGeneratedCommandKind.Phase;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.Phase.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.Phase.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.Phase.Frames = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "slow_time":
                {
                    command.Kind = BondGeneratedCommandKind.SlowTime;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "permille":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n0))
                                    {
                                        command.SlowTime.Permille = n0;
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.SlowTime.Frames = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "teleport":
                {
                    command.Kind = BondGeneratedCommandKind.Teleport;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.Teleport.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "anchor":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.Teleport.Anchor = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "pause_tl":
                {
                    command.Kind = BondGeneratedCommandKind.PauseTl;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.PauseTl.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.PauseTl.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.PauseTl.Frames = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "resume_tl":
                {
                    command.Kind = BondGeneratedCommandKind.ResumeTl;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.ResumeTl.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.ResumeTl.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "reverse_tl":
                {
                    command.Kind = BondGeneratedCommandKind.ReverseTl;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.ReverseTl.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.ReverseTl.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frames":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.ReverseTl.Frames = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                case "seek_tl":
                {
                    command.Kind = BondGeneratedCommandKind.SeekTl;
                    var parsed = global::Needle.JsonValue.Parse(call.ArgumentsJson);
                    if (parsed.Kind == global::Needle.JsonKind.Object)
                        foreach (var member in parsed.Members)
                        {
                            switch (member.Key)
                            {
                                case "who":
                                    if (member.Value.Kind == global::Needle.JsonKind.String)
                                    {
                                        command.SeekTl.Who = Bond_Lego_SayWhoFrom(member.Value.Text);
                                        command.Presence |= 0x1u;
                                    }
                                    break;
                                case "amount":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n1))
                                    {
                                        command.SeekTl.Amount = n1;
                                        command.Presence |= 0x2u;
                                    }
                                    break;
                                case "frame":
                                    if (member.Value.Kind == global::Needle.JsonKind.Number && int.TryParse(member.Value.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n2))
                                    {
                                        command.SeekTl.Frame = n2;
                                        command.Presence |= 0x4u;
                                    }
                                    break;
                            }
                        }
                    return true;
                }
                default: return false;
            }
        }

        static global::Bond.Lego.SayWho Bond_Lego_SayWhoFrom(string text)
        {
            switch (text)
            {
                case "me": return global::Bond.Lego.SayWho.Me;
                case "my_target": return global::Bond.Lego.SayWho.MyTarget;
                case "aimed": return global::Bond.Lego.SayWho.Aimed;
                case "last_attacker": return global::Bond.Lego.SayWho.LastAttacker;
                case "selection": return global::Bond.Lego.SayWho.Selection;
                case "named": return global::Bond.Lego.SayWho.Named;
                case "set": return global::Bond.Lego.SayWho.Set;
                default: return default;
            }
        }

        static global::Bond.Lego.SayShape Bond_Lego_SayShapeFrom(string text)
        {
            switch (text)
            {
                case "added": return global::Bond.Lego.SayShape.Added;
                case "additive": return global::Bond.Lego.SayShape.Additive;
                case "multi": return global::Bond.Lego.SayShape.Multi;
                case "cap": return global::Bond.Lego.SayShape.Cap;
                default: return default;
            }
        }

    }
}
