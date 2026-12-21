using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace TrackSim;

/// <summary>
/// Аргументы событий указателя в мировых координатах трассы.
/// World == null, если указатель вне полотна карты.
/// </summary>
internal sealed record TrackPointerEventArgs(TrackPoint? World, IPointer Pointer, bool IsLeftButton);

/// <summary>
/// Полотно трассы. В отличие от WPF-версии, где каждый кадр создавались
/// десятки Shape-объектов на Canvas, здесь используется немедленный режим
/// рисования через DrawingContext (идиоматичный подход Avalonia).
/// </summary>
internal sealed class TrackView : Control
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<TrackView, IBrush?>(nameof(Background));

    private int _cachedRoadVersion = -1;
    private IReadOnlyList<TrackPoint>? _cachedCenterline;
    private IReadOnlyList<TrackPoint>? _cachedEdgeLeft;
    private IReadOnlyList<TrackPoint>? _cachedEdgeRight;
    private double _scale;
    private double _offsetX;
    private double _offsetY;

    static TrackView()
    {
        AffectsRender<TrackView>(BackgroundProperty);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public TrackMap? Map { get; set; }
    public VehiclePhysics? Car { get; set; }
    public SensorRay[]? Rays { get; set; }
    public IReadOnlyList<TrackPoint>? Path { get; set; }

    /// <summary>Осевая для предпросмотра во время рисования дороги (иначе берётся из Map).</summary>
    public IReadOnlyList<TrackPoint>? CenterlineOverride { get; set; }

    public bool ShowSensors { get; set; }
    public int RoadVersion { get; set; }

    public event EventHandler<TrackPointerEventArgs>? WorldPointerPressed;
    public event EventHandler<TrackPointerEventArgs>? WorldPointerMoved;
    public event EventHandler<TrackPointerEventArgs>? WorldPointerReleased;

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (Background is { } background)
        {
            context.FillRectangle(background, Bounds);
        }

        if (Map is not { } map || Car is not { } car || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        UpdateTransform(map);

        var centerline = CenterlineOverride ?? map.Centerline;
        if (_cachedRoadVersion != RoadVersion || _cachedCenterline is null)
        {
            _cachedCenterline = centerline;
            _cachedEdgeLeft = TrackMap.GetRoadEdge(centerline, -1);
            _cachedEdgeRight = TrackMap.GetRoadEdge(centerline, 1);
            _cachedRoadVersion = RoadVersion;
        }

        AddPolyline(context, centerline, Brush(55, 65, 81), TrackMap.RoadWidth);
        AddPolyline(context, _cachedEdgeLeft!, Brush(226, 232, 240), 4);
        AddPolyline(context, _cachedEdgeRight!, Brush(226, 232, 240), 4);
        AddPolyline(context, centerline, Brush(234, 179, 8), 3, dashed: true);
        if (Path is { } path)
        {
            AddPolyline(context, path, Brush(74, 222, 128), 7);
        }

        foreach (var obstacle in map.Obstacles)
        {
            AddCircle(context, obstacle.Center, obstacle.Radius, Brush(239, 68, 68),
                Brush(127, 29, 29), 2);
        }

        AddMarker(context, map.Start, "A", Brush(56, 189, 248));
        AddMarker(context, map.Finish, "Б", Brush(251, 191, 36));

        if (ShowSensors && Rays is { } rays)
        {
            DrawSensors(context, rays);
        }

        DrawCar(context, car);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var properties = e.GetCurrentPoint(this).Properties;
        if (!properties.IsLeftButtonPressed) return;

        WorldPointerPressed?.Invoke(this,
            new TrackPointerEventArgs(ToWorld(e.GetPosition(this)), e.Pointer, true));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var properties = e.GetCurrentPoint(this).Properties;
        WorldPointerMoved?.Invoke(this,
            new TrackPointerEventArgs(ToWorld(e.GetPosition(this)), e.Pointer, properties.IsLeftButtonPressed));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        WorldPointerReleased?.Invoke(this,
            new TrackPointerEventArgs(ToWorld(e.GetPosition(this)), e.Pointer, false));
        e.Handled = true;
    }
    private void UpdateTransform(TrackMap map)
    {
        _scale = Math.Min((Bounds.Width - 20) / map.Width, (Bounds.Height - 20) / map.Height);
        _offsetX = (Bounds.Width - map.Width * _scale) / 2;
        _offsetY = (Bounds.Height - map.Height * _scale) / 2;
    }

    private TrackPoint? ToWorld(Point position)
    {
        if (Map is not { } map || _scale <= 0)
        {
            return null;
        }

        UpdateTransform(map);
        if (position.X < _offsetX || position.X > _offsetX + map.Width * _scale ||
            position.Y < _offsetY || position.Y > _offsetY + map.Height * _scale)
        {
            return null;
        }

        return new TrackPoint(
            (position.X - _offsetX) / _scale,
            (position.Y - _offsetY) / _scale);
    }

    private Point ToScreen(TrackPoint point) =>
        new(_offsetX + point.X * _scale, _offsetY + point.Y * _scale);

    private static SolidColorBrush Brush(byte r, byte g, byte b, byte a = 255) =>
        new(Color.FromArgb(a, r, g, b));

    private void AddPolyline(DrawingContext context, IReadOnlyList<TrackPoint> points,
        IBrush brush, double worldThickness, bool dashed = false)
    {
        if (points.Count < 2) return;

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(ToScreen(points[0]), false);
            for (var i = 1; i < points.Count; i++)
            {
                g.LineTo(ToScreen(points[i]));
            }
            g.EndFigure(false);
        }

        var pen = new Pen(brush, Math.Max(1, worldThickness * _scale),
            dashed ? new DashStyle(new[] { 12.0, 10.0 }, 0) : null,
            PenLineCap.Round, PenLineJoin.Round);
        context.DrawGeometry(null, pen, geometry);
    }

    private void AddCircle(DrawingContext context, TrackPoint center, double radius,
        IBrush fill, IBrush? outline, double outlineWidth)
    {
        var screenRadius = radius * _scale;
        var pen = outline is null ? null : new Pen(outline, Math.Max(1, outlineWidth * _scale));
        context.DrawEllipse(fill, pen, ToScreen(center), screenRadius, screenRadius);
    }

    private void AddMarker(DrawingContext context, TrackPoint point, string text, IBrush color)
    {
        var markerSize = 30 * _scale;
        var screenPoint = ToScreen(point);
        context.DrawEllipse(color, new Pen(Brush(15, 23, 42), Math.Max(1, 3 * _scale)),
            screenPoint, markerSize / 2, markerSize / 2);

        var label = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold),
            Math.Max(9, 15 * _scale),
            Brush(15, 23, 42))
        {
            TextAlignment = TextAlignment.Center,
            MaxTextWidth = markerSize
        };
        context.DrawText(label, new Point(
            screenPoint.X - markerSize / 2,
            screenPoint.Y - label.Height / 2));
    }

    private void DrawSensors(DrawingContext context, SensorRay[] rays)
    {
        foreach (var ray in rays)
        {
            var isHit = ray.NormalizedDistance < 0.99;
            var isClose = ray.NormalizedDistance < 0.35;
            var rayBrush = isClose
                ? Brush(248, 113, 113, 190)
                : Brush(56, 189, 248, 140);

            var pen = new Pen(rayBrush, Math.Max(1, 1.8 * _scale),
                new DashStyle(new[] { 4.0, 3.0 }, 0));
            context.DrawLine(pen, ToScreen(ray.Start), ToScreen(ray.End));

            if (isHit)
            {
                var end = ToScreen(ray.End);
                context.DrawEllipse(rayBrush, null, end, 3.0 * _scale, 3.0 * _scale);
            }
        }
    }

    private void DrawCar(DrawingContext context, VehiclePhysics car)
    {
        const double wheelLength = 10.0;
        const double wheelWidth = 4.5;
        foreach (var (center, angle, isFront) in car.GetWheels())
        {
            DrawRotatedRectangle(context, ToScreen(center),
                wheelLength * _scale, wheelWidth * _scale, 1.5 * _scale, angle,
                isFront ? Brush(248, 250, 252) : Brush(30, 41, 59),
                new Pen(Brush(15, 23, 42), Math.Max(1, 1.2 * _scale)));
        }

        var bodyFill = car.IsColliding ? Brush(239, 68, 68) : Brush(59, 130, 246);
        var bodyStroke = car.IsColliding ? Brush(254, 202, 202) : Brush(15, 23, 42);
        DrawRotatedRectangle(context, ToScreen(car.Position),
            VehiclePhysics.Length * _scale, VehiclePhysics.Width * _scale, 6 * _scale, car.Heading,
            bodyFill, new Pen(bodyStroke, Math.Max(1.5, (car.IsColliding ? 3.5 : 2.0) * _scale)));

        var windshieldOffset = new TrackPoint(
            car.Position.X + Math.Cos(car.Heading) * (VehiclePhysics.Length * 0.2),
            car.Position.Y + Math.Sin(car.Heading) * (VehiclePhysics.Length * 0.2));
        DrawRotatedRectangle(context, ToScreen(windshieldOffset),
            9 * _scale, (VehiclePhysics.Width - 7) * _scale, 2 * _scale, car.Heading,
            Brush(186, 230, 253), null);
    }

    private static void DrawRotatedRectangle(DrawingContext context, Point center,
        double width, double height, double cornerRadius, double angleRadians,
        IBrush fill, IPen? pen)
    {
        var rect = new RoundedRect(
            new Rect(center.X - width / 2, center.Y - height / 2, width, height), cornerRadius);
        using (context.PushTransform(
            Matrix.CreateTranslation(-center.X, -center.Y) *
            Matrix.CreateRotation(angleRadians) *
            Matrix.CreateTranslation(center.X, center.Y)))
        {
            context.DrawRectangle(fill, pen, rect);
        }
    }
}