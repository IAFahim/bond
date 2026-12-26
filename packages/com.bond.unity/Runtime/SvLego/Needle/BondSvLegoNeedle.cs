using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Bond.Author;
using Bond.Lego;
using Needle;
using UnityEngine;
using UnityEngine.UIElements;
using Toggle = UnityEngine.UIElements.Toggle;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Bond.Unity.SvNeedle.Tests.PlayMode")]

namespace Bond.Unity.SvLego
{
    public sealed class BondSvLegoNeedle : MonoBehaviour
    {
        [Tooltip("The playground whose world the words go to. They are spoken by the HUD's issuer, at Needle's confidence.")]
        public BondSvLegoPlayground Playground;
        [Tooltip("The model file and how many threads Needle uses")]
        public BondSvNeedleSettings Settings;

        public string Status { get; private set; } = "";
        public string LastHeard { get; private set; } = "";
        public int Answers { get; private set; }
        public bool Ready => host != null;
        public bool Waiting => waitingForTicket || waitingForRuleTicket || transcription != null;
        public bool CanListen => whistle != null;
        public bool Talking => talking;
        public readonly List<string> LastReadBack = new List<string>();

        NeedleHost host;
        NeedleChannel channel;
        byte[] queryBytes;
        ulong ticket;
        bool waitingForTicket;
        NeedleHost ruleHost;
        NeedleChannel ruleChannel;
        ulong ruleTicket;
        bool waitingForRuleTicket;
        BondSaySink ruleSink;
        Toggle rulesToggle;
        BondSvLegoPanel hudItIsShownOn;
        Label statusLabel;
        VisualElement readBackBox;
        TextField sentenceField;
        int readBackVersion;
        int readBackShown = -1;

        Model whistleModel;
        Whistle whistle;
        PushToTalk pushToTalk;
        byte[] transcriptBytes;
        WordSlice[] transcriptWords;
        float[] microphoneChunk;
        AudioClip microphoneClip;
        int microphoneRead;
        bool talking;
        Task<string> transcription;

        void OnEnable()
        {
            if (Playground == null || Settings == null)
            {
                Debug.LogError("BondSvLegoNeedle on '" + name + "': assign " + (Playground == null ? "Playground (the BondSvLegoPlayground)" : "Settings (a BondSvNeedleSettings asset)") +
                               " in the Inspector. Bond > Build Sv Lego Playground adds both.", this);
                enabled = false;
                return;
            }
            StartNeedle();
            StartWhistle();
        }

        void StartWhistle()
        {
            if (string.IsNullOrEmpty(Settings.WhistleModelFile)) return;
            string modelPath = Path.Combine(Application.streamingAssetsPath, Settings.WhistleModelFile);
            if (!File.Exists(modelPath)) return;
            whistleModel = Model.Open(modelPath);
            whistle = new Whistle(whistleModel, ThreadPolicy.Game.WithThreads(Mathf.Clamp(Settings.Threads, 1, 4)));
            pushToTalk = new PushToTalk();
            transcriptBytes = new byte[ChannelLimits.QueryCapacity];
            transcriptWords = new WordSlice[64];
            microphoneChunk = new float[Wav.SampleRate];
        }

        string[] WordsWhistleShouldExpect()
        {
            var words = new List<string>(Settings.SpokenWords ?? Array.Empty<string>());
            if (Playground.Session != null) foreach (LegoUnit unit in Playground.Session.Units) words.Add(unit.Name);
            return words.ToArray();
        }

        public bool StartTalking()
        {
            if (whistle == null || talking || transcription != null) return false;
            if (Microphone.devices.Length == 0)
            {
                Status = "No microphone found: type instead";
                return false;
            }
            pushToTalk.Hold();
            microphoneClip = Microphone.Start(null, false, Whistle.MaxSeconds, Wav.SampleRate);
            microphoneRead = 0;
            talking = true;
            Status = "Listening: speak, then let go of Hold to talk";
            return true;
        }

        public void StopTalking()
        {
            if (!talking) return;
            ReadMicrophone();
            Microphone.End(null);
            talking = false;
            Transcribe();
        }

        public bool HearClip(float[] samples16kMono)
        {
            if (whistle == null || talking || transcription != null || samples16kMono == null) return false;
            pushToTalk.Hold();
            pushToTalk.Write(samples16kMono);
            Transcribe();
            return true;
        }

        void ReadMicrophone()
        {
            if (microphoneClip == null) return;
            int written = Microphone.GetPosition(null);
            while (microphoneRead < written)
            {
                int count = Math.Min(microphoneChunk.Length, written - microphoneRead);
                if (count < microphoneChunk.Length)
                {
                    var tail = new float[count];
                    microphoneClip.GetData(tail, microphoneRead);
                    pushToTalk.Write(tail);
                }
                else
                {
                    microphoneClip.GetData(microphoneChunk, microphoneRead);
                    pushToTalk.Write(microphoneChunk);
                }
                microphoneRead += count;
            }
        }

        void Transcribe()
        {
            Whistle speech = whistle;
            PushToTalk recording = pushToTalk;
            byte[] utf8 = transcriptBytes;
            WordSlice[] words = transcriptWords;
            string[] expected = WordsWhistleShouldExpect();
            transcription = Task.Run(() =>
            {
                SpeechSpan heard = recording.Release(speech, utf8, words, null, expected);
                return Encoding.UTF8.GetString(utf8, 0, heard.Utf8Length).Trim();
            });
            Status = "Whistle is writing down what was said";
        }

        void FinishTranscription()
        {
            if (transcription == null || !transcription.IsCompleted) return;
            Task<string> done = transcription;
            transcription = null;
            if (done.IsFaulted)
            {
                Status = "Whistle failed: " + done.Exception?.GetBaseException().Message;
                return;
            }
            string sentence = SpokenNumbers.Digits(done.Result);
            if (sentenceField != null) sentenceField.value = sentence;
            if (string.IsNullOrWhiteSpace(sentence)) { Status = "Whistle heard nothing"; return; }
            Say(sentence);
        }

        void StartNeedle()
        {
            string modelPath = Path.Combine(Application.streamingAssetsPath, Settings.ModelFile ?? "");
            if (!File.Exists(modelPath))
            {
                Status = "No Needle model at Assets/StreamingAssets/" + Settings.ModelFile + ". In the bond repo run: bash eng/needle-unity.sh";
                return;
            }
            queryBytes = new byte[ChannelLimits.QueryCapacity];
            host = new NeedleHost();
            channel = host.StartTyped<BondGeneratedSink, BondGeneratedCommand>(new HostOptions
            {
                ModelPath = modelPath,
                ToolsJson = Encoding.UTF8.GetString(BondGeneratedCommands.Schema.ToArray()),
                StatelessQueries = true,
                Session = new NeedleOptions
                {
                    Threading = ThreadPolicy.Game.WithThreads(Mathf.Clamp(Settings.Threads, 1, 4)),
                    RetrievalTopK = BondGeneratedCommands.ToolCount,
                },
            });
            Status = "Needle is ready: type what should happen and press Say";
        }

        public bool SpeaksRules { get; private set; }

        public void SpeakRules(bool rules)
        {
            if (rules && host != null && ruleHost == null)
            {
                var starting = new NeedleHost();
                try
                {
                    ruleChannel = starting.StartTyped<BondGeneratedRuleSink, BondGeneratedRuleCommand>(new HostOptions
                    {
                        ModelPath = Path.Combine(Application.streamingAssetsPath, Settings.ModelFile ?? ""),
                        ToolsJson = Encoding.UTF8.GetString(BondGeneratedRuleCommands.Schema.ToArray()),
                        StatelessQueries = true,
                        Session = new NeedleOptions
                        {
                            Threading = ThreadPolicy.Game.WithThreads(Mathf.Clamp(Settings.Threads, 1, 4)),
                            RetrievalTopK = BondGeneratedRuleCommands.ToolCount,
                        },
                    });
                    ruleHost = starting;
                }
                catch (Exception failed)
                {
                    starting.Dispose();
                    Status = "Needle could not start for rules: " + failed.Message;
                }
            }
            SpeaksRules = rules && ruleHost != null;
            if (rulesToggle != null) rulesToggle.SetValueWithoutNotify(SpeaksRules);
            if (SpeaksRules) Status = "Say a rule one part at a time: when, if, then, done, then confirm";
        }

        public bool Say(string sentence)
        {
            if (host == null || string.IsNullOrWhiteSpace(sentence)) return false;
            if (Encoding.UTF8.GetByteCount(sentence) > queryBytes.Length)
            {
                Status = "Too long for Needle: at most " + queryBytes.Length + " bytes";
                return false;
            }
            int length = Encoding.UTF8.GetBytes(sentence, 0, sentence.Length, queryBytes, 0);
            LastHeard = sentence;
            if (SpeaksRules)
            {
                if (waitingForRuleTicket) ruleHost.Cancel(ruleTicket);
                waitingForRuleTicket = ruleChannel.TrySubmitQuery(new ReadOnlySpan<byte>(queryBytes, 0, length), out ruleTicket);
                Status = waitingForRuleTicket ? "Needle is reading a rule in: " + sentence : "Needle is busy; try again";
                return waitingForRuleTicket;
            }
            if (waitingForTicket) host.Cancel(ticket);
            waitingForTicket = channel.TrySubmitQuery(new ReadOnlySpan<byte>(queryBytes, 0, length), out ticket);
            Status = waitingForTicket ? "Needle is thinking about: " + sentence : "Needle is busy; try again";
            return waitingForTicket;
        }

        public AdmitResult Hear(string sentence, ReadOnlySpan<BondGeneratedCommand> calls, float confidence)
        {
            LastHeard = sentence ?? "";
            LastReadBack.Clear();
            BondSvLegoSession session = Playground.Session;
            if (session == null)
            {
                Status = "The playground is not running";
                return default;
            }
            AdmitResult result = BondSvLegoSpeech.Speak(session, LastHeard, calls, confidence, Playground.Issuer, Playground.Target, Playground.Speaker, LastReadBack);
            readBackVersion++;
            Status = result.Verdict == Verdict.NeedsConfirm ? "Needs confirm: press Confirm pending (left)"
                : result.Verdict == Verdict.Accepted ? "Done" : "Refused: " + result.Reason;
            return result;
        }

        public AdmitResult HearRule(string sentence, ReadOnlySpan<BondGeneratedRuleCommand> calls, float confidence)
        {
            LastHeard = sentence ?? "";
            LastReadBack.Clear();
            BondSvLegoSession session = Playground.Session;
            if (session == null)
            {
                Status = "The playground is not running";
                return default;
            }
            AdmitResult result = BondSvLegoSpeech.SpeakRule(session, ref ruleSink, calls, confidence, Playground.Issuer, LastReadBack);
            readBackVersion++;
            Status = result.Verdict == Verdict.NeedsConfirm ? "Needs confirm: say confirm, or press Confirm pending (left)" : "Say the next part of the rule";
            return result;
        }

        internal static bool TryReadCalls<T>(ref ChannelReply reply, out ReadOnlySpan<T> calls) where T : unmanaged
        {
            calls = default;
            if (!reply.Reply.HasCalls) return false;
            calls = MemoryMarshal.Cast<byte, T>(Utf8.AsSpan(ref reply.Calls, reply.Reply.Utf8Length));
            return true;
        }

        void Update()
        {
            ShowOnTheHud();
            if (talking) ReadMicrophone();
            FinishTranscription();
            if (host != null)
            {
                while (channel.TryReceive(out ChannelReply reply))
                {
                    if (!waitingForTicket || reply.Ticket != ticket) continue;
                    waitingForTicket = false;
                    Answers++;
                    if (TryReadCalls(ref reply, out ReadOnlySpan<BondGeneratedCommand> calls))
                    {
                        Hear(LastHeard, calls, reply.Reply.Confidence);
                    }
                    else
                    {
                        LastReadBack.Clear();
                        LastReadBack.Add("Needle made no command (" + reply.Reply.Status + (reply.Reply.Failure != FailureReason.None ? ", " + reply.Reply.Failure : "") + ")");
                        readBackVersion++;
                        Status = "Try other words";
                    }
                }
            }
            if (ruleHost != null)
            {
                while (ruleChannel.TryReceive(out ChannelReply reply))
                {
                    if (!waitingForRuleTicket || reply.Ticket != ruleTicket) continue;
                    waitingForRuleTicket = false;
                    Answers++;
                    if (TryReadCalls(ref reply, out ReadOnlySpan<BondGeneratedRuleCommand> calls))
                    {
                        HearRule(LastHeard, calls, reply.Reply.Confidence);
                    }
                    else
                    {
                        LastReadBack.Clear();
                        LastReadBack.Add("Needle made no rule clause (" + reply.Reply.Status + (reply.Reply.Failure != FailureReason.None ? ", " + reply.Reply.Failure : "") + ")");
                        readBackVersion++;
                        Status = "Try other words";
                    }
                }
            }
            RefreshHud();
        }

        void ShowOnTheHud()
        {
            BondSvLegoPanel hud = Playground.Panel;
            if (hud == null || hud == hudItIsShownOn) return;
            hudItIsShownOn = hud;
            VisualElement box = hud.AddPanelAtTopRight("SAY IT IN WORDS (Needle; spoken by the issuer on the left)");
            if (box == null) return;
            var row = new VisualElement { name = "needle-row" };
            row.AddToClassList("bond-row");
            row.style.flexDirection = FlexDirection.Row;
            sentenceField = new TextField { value = Settings.StarterSentence ?? "", name = "needle-sentence" };
            sentenceField.AddToClassList("bond-sv-number");
            var say = new Button(() => Say(sentenceField.value)) { text = "Say", name = "needle-say" };
            say.AddToClassList("bond-btn");
            say.AddToClassList("bond-btn-primary");
            row.Add(sentenceField);
            row.Add(say);
            rulesToggle = new Toggle("Rule") { value = SpeaksRules, name = "needle-rules", tooltip = "Say a rule one part at a time (when, if, then, done, confirm) instead of a command" };
            rulesToggle.RegisterValueChangedCallback(change => SpeakRules(change.newValue));
            row.Add(rulesToggle);
            if (whistle != null)
            {
                var talk = new Button { text = "Hold to talk", name = "needle-talk" };
                talk.AddToClassList("bond-btn");
                talk.RegisterCallback<PointerDownEvent>(_ => StartTalking(), TrickleDown.TrickleDown);
                talk.RegisterCallback<PointerUpEvent>(_ => StopTalking(), TrickleDown.TrickleDown);
                talk.RegisterCallback<PointerLeaveEvent>(_ => StopTalking());
                row.Add(talk);
            }
            box.Add(row);
            statusLabel = new Label { name = "needle-status" };
            statusLabel.AddToClassList("bond-code");
            statusLabel.AddToClassList("bond-sv-wrap");
            box.Add(statusLabel);
            readBackBox = new VisualElement { name = "needle-read-back" };
            box.Add(readBackBox);
            readBackShown = -1;
        }

        void RefreshHud()
        {
            if (statusLabel == null) return;
            statusLabel.text = Status;
            if (readBackShown == readBackVersion) return;
            readBackShown = readBackVersion;
            readBackBox.Clear();
            foreach (string line in LastReadBack)
            {
                var label = new Label(line);
                label.AddToClassList("bond-trace-label");
                label.AddToClassList("bond-sv-wrap");
                readBackBox.Add(label);
            }
        }

        void OnDisable()
        {
            if (talking) Microphone.End(null);
            talking = false;
            try
            {
                transcription?.Wait();
            }
            catch (AggregateException failed)
            {
                Debug.LogException(failed, this);
            }
            transcription = null;
            whistle?.Dispose();
            whistle = null;
            whistleModel?.Dispose();
            whistleModel = null;
            host?.Dispose();
            host = null;
            waitingForTicket = false;
            ruleHost?.Dispose();
            ruleHost = null;
            waitingForRuleTicket = false;
            SpeaksRules = false;
            ruleSink = default;
        }
    }
}
