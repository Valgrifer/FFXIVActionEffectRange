using KamiToolKit.Controls.Builders;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.ComponentNode;
using Lumina.Text.ReadOnly;
using System.Collections.Generic;
using System.Globalization;

namespace ActionEffectRange.UI
{
    // A slider with a text field next to it to type the exact value
    public class SliderInputNode : ResNode
    {
        private const float InputWidth = 56.0f;
        private const float Gap = 4.0f;

        private static readonly HashSet<SliderInputNode> Live = new();

        private readonly float min;
        private readonly float max;
        private readonly int decimals;
        private float value;

        public FloatSliderNode Slider { get; }
        public TextInputNode Input { get; }
        public Action<float>? OnValueUpdate { get; set; }

        public bool IsEnabled
        {
            get => Slider.IsEnabled;
            set
            {
                Slider.IsEnabled = value;
                Input.IsEnabled = value;
            }
        }

        public float Value
        {
            get => value;
            set => SetValue(value, notify: false);
        }

        public SliderInputNode(float value, float min, float max, float step, int decimals)
        {
            this.min = min;
            this.max = max;
            this.decimals = decimals;
            this.value = Clamp(value);

            Slider = new FloatSliderNode
            {
                Min = min,
                Max = max,
                Step = step,
                Value = this.value,
                OnValueUpdate = v => SetValue(v, notify: true, updateSlider: false),
            };
            Slider.FloatValueNode.IsVisible = false;
            Slider.AttachNode(this);

            Input = new TextInputNode
            {
                String = Format(this.value),
                ShowLimitText = false,
                OnInputComplete = ParseInput,
                OnUnfocused = () => ParseInput(Input!.String),
            };
            Input.AttachNode(this);
            Size = new Vector2(100.0f, 24.0f);
            Live.Add(this);
        }

        // The text set before the owning window is fully set up gets cleared, so
        // windows call this every frame: shows the value again when the displayed
        // text differs, unless the user is typing in the field.
        // The text is checked after a change or an edit, and otherwise only from
        //  time to time (it is not read and formatted on every frame).
        private const int RecheckFrames = 60;
        private static int frame;
        private bool synced;

        public static void SyncAll()
        {
            var recheck = ++frame % RecheckFrames == 0;
            foreach (var node in Live)
            {
                if (node.Input.IsFocused)
                {
                    node.synced = false;
                    continue;
                }
                if (node.synced && !recheck) continue;
                var text = node.Format(node.value);
                if (node.Input.CurrentTextNode.String.ExtractText() != text)
                    node.Input.SetValueSilent(text);
                node.synced = true;
            }
        }

        protected override void Dispose(bool isNativeDestructor)
        {
            Live.Remove(this);
            base.Dispose(isNativeDestructor);
        }

        protected override void OnSizeChanged()
        {
            base.OnSizeChanged();
            Slider.Size = new Vector2(MathF.Max(1.0f, Width - InputWidth - Gap), Height);
            Input.Size = new Vector2(InputWidth, Height);
            Input.Position = new Vector2(MathF.Max(0.0f, Width - InputWidth), 0.0f);
            // The game shows a "length/max" counter behind the value; keep it hidden
            Input.TextLimitsNode.IsVisible = false;
            Input.TextLimitsNode.Scale = Vector2.Zero;
        }

        private void ParseInput(ReadOnlySeString input)
        {
            var text = input.ExtractText().Trim().Replace(',', '.');
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                SetValue(parsed, notify: true);
            else
                Input.SetValueSilent(Format(value));
        }

        private void SetValue(float newValue, bool notify, bool updateSlider = true)
        {
            newValue = MathF.Round(Clamp(newValue), decimals);
            var changed = newValue != value;
            value = newValue;
            if (updateSlider) Slider.SetValueSilent(value);
            Input.SetValueSilent(Format(value));
            synced = false;     // checked again next frame
            if (notify && changed) OnValueUpdate?.Invoke(value);
        }

        private float Clamp(float v) => Math.Clamp(v, min, max);

        private string Format(float v)
            => v.ToString($"F{decimals}", CultureInfo.InvariantCulture);
    }

    public static class SliderInputBuilderExtensions
    {
        public static NodeBuilder SliderInput(this NodeBuilder builder, float value,
            float min, float max, float step, int decimals, Action<float> onValueUpdate,
            out SliderInputNode node, Action<SliderInputNode>? configure = null)
        {
            node = new SliderInputNode(value, min, max, step, decimals)
            {
                OnValueUpdate = onValueUpdate,
            };
            configure?.Invoke(node);
            return builder.AddNode(node);
        }

        public static NodeBuilder SliderInput(this NodeBuilder builder, float value,
            float min, float max, float step, int decimals, Action<float> onValueUpdate,
            Action<SliderInputNode>? configure = null)
            => builder.SliderInput(value, min, max, step, decimals, onValueUpdate, out _, configure);
    }
}
