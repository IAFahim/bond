using System;
using System.Collections.Generic;
using System.Text;
using Bond.Lego;
using Bond.Unity.Sv;
using UnityEngine;
using UnityEngine.UIElements;

namespace Bond.Unity.SvLego
{
    /// <summary>
    /// The playground HUD, built in code on the package's stylesheet.
    ///   top:    frame, sv digest, rule fires, run/pause, one step, speed, rewind and replay, go back, reset
    ///   left:   the units with their sv values; click one to make it the target
    ///   middle: say a command (verb buttons, issuer, confidence, amount, frames), press an input, confirm
    ///   right:  type a rule (exact text or words), check it, arm it; arm a pack rule; armed rules with revoke
    ///   bottom: the trace: verdicts, fires, rewinds
    /// </summary>
    public sealed class BondSvLegoPanel
    {
        readonly BondSvLegoPlayground pg;
        VisualElement root;
        Label frameLabel, digestLabel, firesLabel, pendingLabel, resultLabel, exactLabel, wordsLabel, summaryLabel, speedLabel;
        Button runButton;
        ScrollView unitList, armedList, traceList;
        readonly List<Button> unitRows = new List<Button>();
        TextField ruleField, amountField, framesField;
        SliderInt confidence;
        DropdownField issuer, speaker;
        BondSvRuleCheck lastCheck;
        string armedKey = "";
        int traceSeen = -1;
        float sinceRefresh;

        public BondSvLegoPanel(BondSvLegoPlayground playground)
        {
            pg = playground;
        }

        BondSvLegoSession S => pg.Session;

        // Exposed for tests and for anyone driving the HUD from code.
        public VisualElement Root => root;
        public string ResultText => resultLabel?.text ?? "";
        public string ExactText => exactLabel?.text ?? "";
        public string WordsText => wordsLabel?.text ?? "";
        public string FrameText => frameLabel?.text ?? "";
        public int UnitRowCount => unitRows.Count;

        public void Build(VisualElement host, StyleSheet style)
        {
            Clear();
            root = new VisualElement { name = "bond-sv-root" };
            root.AddToClassList("bond-root");
            root.style.flexGrow = 1;
            if (style != null) root.styleSheets.Add(style);
            host.Add(root);

            // ---- top bar
            var bar = Row("bond-bar");
            bar.Add(Text("BOND × SV · LEGO PLAYGROUND", "bond-title"));
            frameLabel = Text("FRAME 0", "bond-metric");
            digestLabel = Text("SV DIGEST", "bond-metric");
            digestLabel.AddToClassList("bond-hash");
            firesLabel = Text("FIRES 0", "bond-metric");
            pendingLabel = Text("", "bond-metric");
            bar.Add(frameLabel); bar.Add(digestLabel); bar.Add(firesLabel); bar.Add(pendingLabel);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            bar.Add(spacer);
            runButton = SmallButton("Pause", () => { S.Driver.Paused = !S.Driver.Paused; });
            bar.Add(runButton);
            bar.Add(SmallButton("Step", () => { S.Driver.Paused = true; S.Step(); }));
            speedLabel = Text("20 fps", "bond-metric-small");
            var speed = new SliderInt(1, 60) { value = Mathf.RoundToInt(S.Driver.StepsPerSecond) };
            speed.style.width = 110;
            speed.RegisterValueChangedCallback(e => { S.Driver.StepsPerSecond = e.newValue; });
            bar.Add(speed); bar.Add(speedLabel);
            bar.Add(SmallButton("Rewind 30 & replay", () => S.RewindAndReplay(30)));
            bar.Add(SmallButton("Back 30", () => { if (S.GoBack(30)) S.Driver.Paused = true; }));
            bar.Add(SmallButton("Reset", () => pg.ResetWorld()));
            root.Add(bar);

            // ---- body: a left column, the scene in the middle, a right column
            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            body.style.marginTop = 8;
            root.Add(body);
            var left = Column(420);
            var gap = new VisualElement();
            gap.style.flexGrow = 1;
            gap.pickingMode = PickingMode.Ignore;
            var right = Column(460);
            body.Add(left); body.Add(gap); body.Add(right);

            // units
            var units = Panel();
            units.Add(Text("UNITS (sv Lego pack) - click to target", "bond-section"));
            unitList = Scroll(300);
            for (int i = 0; i < S.Units.Count; i++)
            {
                int index = i;
                var b = new Button(() => pg.Target = index) { name = "unit-" + i };
                b.AddToClassList("bond-btn-sm");
                b.style.unityTextAlign = TextAnchor.MiddleLeft;
                b.style.marginBottom = 3;
                unitRows.Add(b);
                unitList.Add(b);
            }
            units.Add(unitList);
            var speakerNames = new List<string>();
            foreach (LegoUnit u in S.Units) speakerNames.Add(u.Name);
            speaker = new DropdownField("Speaker", speakerNames, 0);
            speaker.RegisterValueChangedCallback(_ => pg.Speaker = speaker.index);
            units.Add(Field(speaker));
            left.Add(units);

            // commands
            var say = Panel();
            say.Add(Text("SAY A COMMAND (to the target)", "bond-section"));
            issuer = new DropdownField("Issuer", new List<string>(BondSvLegoSession.IssuerNames), pg.Issuer);
            issuer.RegisterValueChangedCallback(_ => pg.Issuer = (ushort)Math.Max(0, issuer.index));
            say.Add(Field(issuer));
            confidence = new SliderInt("Confidence (bp)", 0, 10000) { value = pg.ConfidenceBp, showInputField = true };
            confidence.RegisterValueChangedCallback(e => pg.ConfidenceBp = e.newValue);
            Field(confidence);
            var confidenceInput = confidence.Q<TextField>();
            if (confidenceInput != null) confidenceInput.style.minWidth = 64;
            say.Add(confidence);
            var numbers = Row("bond-row");
            amountField = new TextField("Amount") { value = "0" };
            framesField = new TextField("Frames") { value = "0" };
            amountField.style.flexGrow = 1; framesField.style.flexGrow = 1;
            amountField.style.flexBasis = 0; framesField.style.flexBasis = 0;
            numbers.Add(Field(amountField, 56)); numbers.Add(Field(framesField, 56));
            say.Add(numbers);
            say.Add(Text("0 means \"not said\": the verb's default applies", "bond-metric-small"));
            var verbs = new VisualElement();
            verbs.style.flexDirection = FlexDirection.Row;
            verbs.style.flexWrap = Wrap.Wrap;
            for (int v = 0; v < S.Verbs.Count; v++)
            {
                string name = S.Verbs[v];
                if (S.RecipeOf((ushort)v) == Recipe.ArmReactor) continue;
                var b = SmallButton(name + " (" + S.RiskOf((ushort)v) + ")", () => SayVerb(name));
                b.name = "verb-" + name;
                b.style.marginBottom = 4;
                verbs.Add(b);
            }
            say.Add(verbs);
            say.Add(Text("INPUTS (rules can trigger on these)", "bond-section"));
            var inputs = Row("bond-row");
            foreach (string input in S.InputNames())
            {
                string captured = input;
                inputs.Add(SmallButton("Press " + input, () => S.PressInput(captured, pg.Target)));
            }
            say.Add(inputs);
            var pending = Row("bond-row");
            var confirm = new Button(() => Show(S.Confirm(pg.Issuer))) { text = "Confirm pending" };
            confirm.AddToClassList("bond-btn"); confirm.AddToClassList("bond-btn-confirm");
            var cancel = new Button(() => S.Cancel(pg.Issuer)) { text = "Cancel pending" };
            cancel.AddToClassList("bond-btn"); cancel.AddToClassList("bond-btn-cancel");
            pending.Add(confirm); pending.Add(cancel);
            say.Add(pending);
            resultLabel = Text("Pick a target above, then a verb.", "bond-code");
            say.Add(resultLabel);
            left.Add(say);

            // rules
            var rules = Panel();
            rules.Add(Text("RULES (exact text or words)", "bond-section"));
            ruleField = new TextField { multiline = true, value = "When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames." };
            ruleField.style.minHeight = 48;
            ruleField.style.whiteSpace = WhiteSpace.Normal;
            rules.Add(ruleField);
            var ruleButtons = Row("bond-row");
            var check = new Button(() => CheckRule()) { text = "Check" };
            check.AddToClassList("bond-btn");
            var arm = new Button(() => ArmRule()) { text = "Arm rule" };
            arm.AddToClassList("bond-btn"); arm.AddToClassList("bond-btn-primary");
            ruleButtons.Add(check); ruleButtons.Add(arm);
            rules.Add(ruleButtons);
            exactLabel = Wrapped(Text("", "bond-code"));
            wordsLabel = Wrapped(Text("", "bond-words"));
            summaryLabel = Wrapped(Text("", "bond-loop-ok"));
            rules.Add(exactLabel); rules.Add(wordsLabel); rules.Add(summaryLabel);
            rules.Add(Text("PACK RULES (rules.bond.json)", "bond-section"));
            var presets = Scroll(150);
            for (int i = 0; i < BondGeneratedRules.Count; i++)
            {
                int index = i;
                var row = Row("bond-grant-row");
                var label = Text(BondGeneratedRules.Words[i], "bond-trace-label");
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.flexShrink = 1;
                row.Add(label);
                row.Add(SmallButton("Arm", () => { Show(S.ArmPackRule(index, out _)); ruleField.value = BondGeneratedRules.Texts[index]; CheckRule(); }));
                presets.Add(row);
            }
            rules.Add(presets);
            rules.Add(Text("ARMED RULES", "bond-section"));
            armedList = Scroll(130);
            rules.Add(armedList);
            right.Add(rules);

            // ---- the trace, under the rules
            var bottom = Panel();
            bottom.Add(Text("TRACE", "bond-section"));
            traceList = Scroll(170);
            bottom.Add(traceList);
            right.Add(bottom);

            Refresh(1f);
        }

        public void Clear()
        {
            root?.RemoveFromHierarchy();
            root = null;
            unitRows.Clear();
            armedKey = "";
            traceSeen = -1;
        }

        // ------------------------------------------------------------------ actions

        public void SayVerb(string verb)
        {
            int amount = ParseInt(amountField?.value), frames = ParseInt(framesField?.value);
            Show(S.Say(verb, pg.Target, amount, frames, pg.Issuer, pg.ConfidenceBp, pg.Speaker));
        }

        public void SetRuleText(string text)
        {
            if (ruleField != null) ruleField.value = text;
        }

        public BondSvRuleCheck CheckRule()
        {
            lastCheck = S.CheckRule(ruleField != null ? ruleField.value : "");
            exactLabel.text = lastCheck.Ok ? lastCheck.Exact : "";
            wordsLabel.text = lastCheck.Ok ? lastCheck.Words : "";
            summaryLabel.text = lastCheck.Summary;
            summaryLabel.EnableInClassList("bond-loop-ok", lastCheck.Ok && !lastCheck.HasLoop);
            summaryLabel.EnableInClassList("bond-loop-bad", !lastCheck.Ok || lastCheck.HasLoop);
            return lastCheck;
        }

        public AdmitResult ArmRule()
        {
            BondSvRuleCheck c = CheckRule();
            AdmitResult r = S.ArmRule(ruleField.value, pg.Issuer, pg.ConfidenceBp);
            if (c.Ok) Show(r);
            return r;
        }

        void Show(AdmitResult r)
        {
            if (resultLabel == null) return;
            string what = r.Verdict == Verdict.Accepted ? "Accepted" : r.Verdict == Verdict.NeedsConfirm ? "Needs confirm: press Confirm pending" : "Rejected: " + r.Reason;
            resultLabel.text = what + (r.Verdict == Verdict.Accepted && r.Grants > 0 ? " (grant " + r.FirstGrant + ")" : "");
        }

        // ------------------------------------------------------------------ refresh

        public void Refresh(float dt)
        {
            if (root == null || S == null) return;
            sinceRefresh += dt;
            if (sinceRefresh < 0.1f) return;
            sinceRefresh = 0f;

            var d = S.Driver;
            frameLabel.text = "FRAME " + d.Frame;
            digestLabel.text = "SV " + S.World.LastDigest.ToString("X16");
            firesLabel.text = "FIRES " + d.FiresTotal;
            pendingLabel.text = S.HasPending(pg.Issuer) ? "PENDING CONFIRM" : "";
            runButton.text = d.Paused ? "Run" : "Pause";
            speedLabel.text = Mathf.RoundToInt(d.StepsPerSecond) + " fps";

            var sb = new StringBuilder(96);
            for (int i = 0; i < unitRows.Count; i++)
            {
                sb.Clear();
                sb.Append(i == pg.Target ? "▶ " : "   ").Append(S.Units[i].Name).Append("  HP ").Append(S.Health(i)).Append('/').Append(S.MaxHealth(i))
                  .Append("  SH ").Append(S.Shield(i)).Append("  PW ").Append(S.Power(i));
                if (S.Level(i, LegoPackSv.Event.LowHealth)) sb.Append("  [LowHealth]");
                if (S.Level(i, LegoPackSv.Event.Stunned)) sb.Append("  [Stunned]");
                if (S.Level(i, LegoPackSv.Event.Dead)) sb.Append("  [Dead]");
                unitRows[i].text = sb.ToString();
            }

            List<(uint Grant, string Text)> armed = S.ArmedRules();
            var key = new StringBuilder();
            foreach (var a in armed) key.Append(a.Grant).Append(';');
            if (key.ToString() != armedKey)
            {
                armedKey = key.ToString();
                armedList.Clear();
                foreach (var a in armed)
                {
                    uint grant = a.Grant;
                    var row = Row("bond-grant-row");
                    var label = Text("#" + grant + "  " + a.Text, "bond-trace-label");
                    label.style.whiteSpace = WhiteSpace.Normal;
                    label.style.flexShrink = 1;
                    row.Add(label);
                    row.Add(SmallButton("Revoke", () => Show(S.Revoke(grant))));
                    armedList.Add(row);
                }
                if (armed.Count == 0) armedList.Add(Text("none: arm a rule above", "bond-trace-label"));
            }

            IReadOnlyList<BondSvTraceLine> trace = d.Trace;
            if (trace.Count != traceSeen || (trace.Count > 0 && traceList.childCount == 0))
            {
                traceSeen = trace.Count;
                traceList.Clear();
                for (int i = trace.Count - 1; i >= 0 && i >= trace.Count - 40; i--)
                    traceList.Add(Text("[" + trace[i].Frame + "] " + trace[i].Text, "bond-trace-label"));
            }
        }

        // ------------------------------------------------------------------ pieces

        static int ParseInt(string s) => int.TryParse(s, out int v) ? v : 0;

        static Label Text(string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            return l;
        }

        static VisualElement Row(string cls)
        {
            var r = new VisualElement();
            r.AddToClassList(cls);
            r.style.flexDirection = FlexDirection.Row;
            return r;
        }

        static VisualElement Panel()
        {
            var p = new VisualElement();
            p.AddToClassList("bond-panel");
            p.style.width = new StyleLength(StyleKeyword.Auto);
            p.style.marginBottom = 8;
            return p;
        }

        static VisualElement Column(float width)
        {
            var c = new VisualElement();
            c.style.flexDirection = FlexDirection.Column;
            c.style.width = width;
            return c;
        }

        static Label Wrapped(Label l)
        {
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.flexShrink = 1;
            return l;
        }

        /// <summary>Field labels readable on the dark panels, and narrow enough to leave room for the value.</summary>
        static T Field<T>(T field, float labelWidth = 110) where T : VisualElement
        {
            var label = field.Q<Label>(className: "unity-base-field__label");
            if (label != null)
            {
                label.style.color = new Color(0.66f, 0.78f, 0.9f);
                label.style.minWidth = labelWidth;
                label.style.width = labelWidth;
            }
            field.style.marginBottom = 4;
            return field;
        }

        static ScrollView Scroll(float maxHeight)
        {
            var s = new ScrollView();
            s.AddToClassList("bond-scroll");
            s.style.maxHeight = maxHeight;
            return s;
        }

        static Button SmallButton(string text, Action click)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("bond-btn-sm");
            return b;
        }
    }
}
