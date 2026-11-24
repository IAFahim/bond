using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Bond.Lego;
using Needle;
using UnityEngine;
using UnityEngine.UIElements;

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
        public bool Waiting => waitingForTicket;
        public readonly List<string> LastReadBack = new List<string>();

        NeedleHost host;
        NeedleChannel channel;
        byte[] queryBytes;
        ulong ticket;
        bool waitingForTicket;
        BondSvLegoPanel hudItIsShownOn;
        Label statusLabel;
        VisualElement readBackBox;
        TextField sentenceField;
        int readBackVersion;
        int readBackShown = -1;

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

        public bool Say(string sentence)
        {
            if (host == null || string.IsNullOrWhiteSpace(sentence)) return false;
            if (Encoding.UTF8.GetByteCount(sentence) > queryBytes.Length)
            {
                Status = "Too long for Needle: at most " + queryBytes.Length + " bytes";
                return false;
            }
            int length = Encoding.UTF8.GetBytes(sentence, 0, sentence.Length, queryBytes, 0);
            if (waitingForTicket) host.Cancel(ticket);
            waitingForTicket = channel.TrySubmitQuery(new ReadOnlySpan<byte>(queryBytes, 0, length), out ticket);
            LastHeard = sentence;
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

        void Update()
        {
            ShowOnTheHud();
            if (host != null)
            {
                while (channel.TryReceive(out ChannelReply reply))
                {
                    if (!waitingForTicket || reply.Ticket != ticket) continue;
                    waitingForTicket = false;
                    Answers++;
                    if (reply.Reply.HasCalls)
                    {
                        ReadOnlySpan<BondGeneratedCommand> calls = MemoryMarshal.Cast<byte, BondGeneratedCommand>(Utf8.AsSpan(ref reply.Calls, reply.Reply.Utf8Length));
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
            host?.Dispose();
            host = null;
            waitingForTicket = false;
        }
    }
}
