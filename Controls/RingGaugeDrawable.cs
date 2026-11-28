using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.Models;

namespace PingMyNetwork.Controls
{
    /// <summary>
    /// Draws a 270 degree value gauge with a knob at the value.
    /// </summary>
    public sealed class RingGaugeDrawable : IDrawable
    {
        #region Variables

        /// <summary>
        /// Arc start angle, in degrees counterclockwise from three o'clock.
        /// </summary>
        private const float START_ANGLE = 225f;

        /// <summary>
        /// Arc sweep in degrees, leaving a 90 degree gap at the bottom.
        /// </summary>
        private const float SWEEP_DEGREES = 270f;

        /// <summary>
        /// Radius of the knob that marks the current value, as a multiple of the stroke width.
        /// </summary>
        private const float KNOB_RADIUS_RATIO = 0.78f;

        /// <summary>
        /// Stroke width of the knob outline, as a multiple of the arc stroke width.
        /// </summary>
        private const float KNOB_STROKE_RATIO = 0.34f;

        #endregion

        #region Properties

        /// <summary>
        /// Position of the value across its range, from 0 to 1.
        /// </summary>
        public float Fraction { get; set; }

        /// <summary>
        /// The arc colour.
        /// </summary>
        public Color ArcColor { get; set; } = Colors.Gray;

        /// <summary>
        /// The unfilled remainder of the gauge.
        /// </summary>
        public Color TrackColor { get; set; } = Colors.LightGray;

        /// <summary>
        /// Fill colour inside the knob.
        /// </summary>
        public Color KnobFill { get; set; } = Colors.White;

        /// <summary>
        /// Stroke width of both arcs.
        /// </summary>
        public float StrokeWidth { get; set; } = 16f;

        /// <summary>
        /// Hides the knob while there is no value to mark.
        /// </summary>
        public bool ShowKnob { get; set; } = true;

        /// <summary>
        /// Labelled marks drawn inside the arc.
        /// </summary>
        public IReadOnlyList<GaugeTick> Ticks { get; set; } = [];

        /// <summary>
        /// Colour of the marks and their labels.
        /// </summary>
        public Color TickColor { get; set; } = Colors.Gray;

        #endregion

        #region Methods

        /// <summary>
        /// Draws the track, the filled section and the knob.
        /// </summary>
        /// <param name="canvas">The canvas to draw on.</param>
        /// <param name="dirtyRect">The area being redrawn.</param>
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            float knobRadius = StrokeWidth * KNOB_RADIUS_RATIO;

            // The knob overhangs the arc, so inset by whichever is wider.
            float inset = Math.Max(StrokeWidth / 2f, knobRadius) + 2f;
            float size = Math.Min(dirtyRect.Width, dirtyRect.Height) - (inset * 2f);

            if (size <= 0)
            {
                return;
            }

            float radius = size / 2f;
            PointF centre = new(dirtyRect.Center.X, dirtyRect.Center.Y);
            RectF bounds = new(centre.X - radius, centre.Y - radius, size, size);
            float clamped = Math.Clamp(Fraction, 0f, 1f);
            float swept = SWEEP_DEGREES * clamped;

            canvas.SaveState();

            canvas.StrokeSize = StrokeWidth;
            canvas.StrokeLineCap = LineCap.Round;

            canvas.StrokeColor = TrackColor;
            canvas.DrawArc(
                bounds,
                START_ANGLE,
                START_ANGLE - SWEEP_DEGREES,
                clockwise: true,
                closed: false);

            if (swept > 0.5f)
            {
                canvas.StrokeColor = ArcColor;
                canvas.DrawArc(
                    bounds,
                    START_ANGLE,
                    START_ANGLE - swept,
                    clockwise: true,
                    closed: false);
            }

            if (Ticks.Count > 0)
            {
                DrawTicks(canvas, centre, radius);
            }

            if (ShowKnob && (clamped > 0f))
            {
                DrawKnob(canvas, centre, radius, START_ANGLE - swept, knobRadius);
            }

            canvas.RestoreState();
        }

        /// <summary>
        /// Draws each scale mark as a short line inside the arc, with its value further in.
        /// </summary>
        /// <param name="canvas">The canvas to draw on.</param>
        /// <param name="centre">Centre of the gauge.</param>
        /// <param name="radius">Radius of the arc.</param>
        private void DrawTicks(ICanvas canvas, PointF centre, float radius)
        {
            float outer = radius - (StrokeWidth / 2f) - 5f;
            float inner = outer - 6f;
            float labelRadius = inner - 13f;

            canvas.StrokeSize = 1.5f;
            canvas.StrokeColor = TickColor;
            canvas.FontColor = TickColor;
            canvas.FontSize = (float)ResourceLookup.Get("FontCaption", 11d);

            foreach (GaugeTick tick in Ticks)
            {
                double radians = (START_ANGLE - (SWEEP_DEGREES * tick.Fraction)) * Math.PI / 180.0;
                float cos = (float)Math.Cos(radians);
                float sin = (float)Math.Sin(radians);

                canvas.DrawLine(centre.X + (outer * cos), centre.Y - (outer * sin), centre.X + (inner * cos), centre.Y - (inner * sin));
                canvas.DrawString(
                    tick.Label,
                    centre.X + (labelRadius * cos) - 20f,
                    centre.Y - (labelRadius * sin) - 7f,
                    40f,
                    14f,
                    HorizontalAlignment.Center,
                    VerticalAlignment.Center);
            }
        }

        /// <summary>
        /// Draws the ring-shaped knob that marks the current value.
        /// </summary>
        /// <param name="canvas">The canvas to draw on.</param>
        /// <param name="centre">Centre of the gauge.</param>
        /// <param name="radius">Radius of the arc the knob rides.</param>
        /// <param name="angleDegrees">Where on the arc the knob sits.</param>
        /// <param name="knobRadius">Radius of the knob itself.</param>
        private void DrawKnob(
            ICanvas canvas,
            PointF centre,
            float radius,
            float angleDegrees,
            float knobRadius)
        {
            double radians = angleDegrees * Math.PI / 180.0;

            // Canvas y grows downward, so the sine term is subtracted to keep angles conventional.
            float x = centre.X + (radius * (float)Math.Cos(radians));
            float y = centre.Y - (radius * (float)Math.Sin(radians));

            canvas.FillColor = KnobFill;
            canvas.FillCircle(x, y, knobRadius);

            canvas.StrokeSize = StrokeWidth * KNOB_STROKE_RATIO;
            canvas.StrokeColor = ArcColor;
            canvas.DrawCircle(x, y, knobRadius);
        }

        #endregion
    }
}
