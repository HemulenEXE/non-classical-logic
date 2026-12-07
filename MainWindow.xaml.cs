using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WpfApp1;

public partial class MainWindow : Window
{
    private readonly TrackMap _map = new(1000, 600);
    private IReadOnlyList<TrackPoint>? _currentPath;
    private List<TrackPoint>? _draftRoad;
    private bool _isDrawingRoad;
    private double _scale;
    private double _offsetX;
    private double _offsetY;

    public MainWindow()
    {
        InitializeComponent();
        _map.Generate((int)ObstacleSlider.Value, Random.Shared);
        Loaded += (_, _) => DrawMap();
    }

    private void GenerateButton_Click(object sender, RoutedEventArgs e)
    {
        _draftRoad = null;
        _map.Generate((int)ObstacleSlider.Value, Random.Shared);
        _currentPath = null;
        StatusText.Text = "Новая дорога сгенерирована. Нажмите «Проверить проходимость», чтобы найти путь.";
        DrawMap();
    }

    private void CheckButton_Click(object sender, RoutedEventArgs e)
    {
        var result = _map.FindPath();
        _currentPath = result?.Points;
        StatusText.Text = result is null
            ? "Проезд невозможен: автомобиль не может пройти между А и Б, не задев препятствия или границы дороги."
            : $"Проезд возможен. Длина маршрута автомобиля — {result.Length:0} усл. ед.";
        DrawMap();
    }

    private void ObstacleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ObstaclePercentText is not null)
        {
            ObstaclePercentText.Text = $"{(int)e.NewValue}%";
        }
    }

    private void TrackCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawMap();

    private void TrackCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var point = ToWorld(e.GetPosition(TrackCanvas));
        if (point is null)
        {
            return;
        }

        switch (TrackToolComboBox.SelectedIndex)
        {
            case 0:
                if (_map.AddObstacle(point.Value))
                {
                    InvalidatePath("Препятствие добавлено.");
                }
                else
                {
                    StatusText.Text = "Препятствия можно размещать только на дорожном полотне.";
                }
                break;
            case 1:
                if (_map.RemoveNearestObstacle(point.Value))
                {
                    InvalidatePath("Препятствие удалено.");
                }
                else
                {
                    StatusText.Text = "Рядом с указателем нет препятствия.";
                }
                break;
            case 2:
                _draftRoad = new List<TrackPoint> { _map.Start };
                AddDraftPoint(point.Value);
                _currentPath = null;
                _isDrawingRoad = true;
                TrackCanvas.CaptureMouse();
                DrawMap();
                StatusText.Text = "Ведите мышью, чтобы нарисовать дорогу от А к Б.";
                break;
            case 3:
                if (_map.MoveStart(point.Value))
                {
                    InvalidatePath("Точка А перемещена.");
                }
                else
                {
                    StatusText.Text = "Точки А и Б должны находиться на расстоянии друг от друга.";
                }
                break;
            case 4:
                if (_map.MoveFinish(point.Value))
                {
                    InvalidatePath("Точка Б перемещена.");
                }
                else
                {
                    StatusText.Text = "Точки А и Б должны находиться на расстоянии друг от друга.";
                }
                break;
        }
    }

    private void TrackCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDrawingRoad || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var point = ToWorld(e.GetPosition(TrackCanvas));
        if (point is not null && AddDraftPoint(point.Value))
        {
            DrawMap();
        }
    }

    private void TrackCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDrawingRoad && _draftRoad is not null)
        {
            _map.SetRoad(_draftRoad);
            _draftRoad = null;
            _isDrawingRoad = false;
            TrackCanvas.ReleaseMouseCapture();
            InvalidatePath("Дорога обновлена.");
        }
    }

    private bool AddDraftPoint(TrackPoint point)
    {
        if (_draftRoad is null || Distance(_draftRoad[^1], point) < 8 ||
            Distance(_map.Start, point) < 8 || Distance(_map.Finish, point) < 8)
        {
            return false;
        }

        _draftRoad.Add(point);
        return true;
    }

    private void InvalidatePath(string message)
    {
        _currentPath = null;
        StatusText.Text = $"{message} Нажмите «Проверить проходимость», чтобы проверить проезд.";
        DrawMap();
    }

    private TrackPoint? ToWorld(Point position)
    {
        if (_scale <= 0 ||
            position.X < _offsetX || position.X > _offsetX + _map.Width * _scale ||
            position.Y < _offsetY || position.Y > _offsetY + _map.Height * _scale)
        {
            return null;
        }

        return new TrackPoint(
            (position.X - _offsetX) / _scale,
            (position.Y - _offsetY) / _scale);
    }

    private Point ToScreen(TrackPoint point) =>
        new(_offsetX + point.X * _scale, _offsetY + point.Y * _scale);

    private void DrawMap()
    {
        if (TrackCanvas is null || TrackCanvas.ActualWidth <= 0 || TrackCanvas.ActualHeight <= 0)
        {
            return;
        }

        TrackCanvas.Children.Clear();
        _scale = Math.Min((TrackCanvas.ActualWidth - 20) / _map.Width,
            (TrackCanvas.ActualHeight - 20) / _map.Height);
        _offsetX = (TrackCanvas.ActualWidth - _map.Width * _scale) / 2;
        _offsetY = (TrackCanvas.ActualHeight - _map.Height * _scale) / 2;

        var centerline = GetDisplayedCenterline();
        AddPolyline(centerline, Color.FromRgb(55, 65, 81), TrackMap.RoadWidth);
        AddPolyline(TrackMap.GetRoadEdge(centerline, -1), Color.FromRgb(226, 232, 240), 4);
        AddPolyline(TrackMap.GetRoadEdge(centerline, 1), Color.FromRgb(226, 232, 240), 4);
        AddPolyline(centerline, Color.FromRgb(234, 179, 8), 3, true);

        if (_currentPath is not null)
        {
            AddPolyline(_currentPath, Color.FromRgb(74, 222, 128), 7);
        }

        foreach (var obstacle in _map.Obstacles)
        {
            AddCircle(obstacle.Center, obstacle.Radius, Color.FromRgb(239, 68, 68),
                Color.FromRgb(127, 29, 29), 2);
        }

        AddMarker(_map.Start, "A", Color.FromRgb(56, 189, 248));
        AddMarker(_map.Finish, "Б", Color.FromRgb(251, 191, 36));
    }

    private IReadOnlyList<TrackPoint> GetDisplayedCenterline()
    {
        if (_draftRoad is null)
        {
            return _map.Centerline;
        }

        var line = new List<TrackPoint>(_draftRoad);
        line.Add(_map.Finish);
        return line;
    }

    private void AddPolyline(IReadOnlyList<TrackPoint> points, Color color, double worldThickness, bool dashed = false)
    {
        if (points.Count < 2)
        {
            return;
        }

        var line = new Polyline
        {
            Points = new PointCollection(points.Select(ToScreen)),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = Math.Max(1, worldThickness * _scale),
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            IsHitTestVisible = false
        };
        if (dashed)
        {
            line.StrokeDashArray = new DoubleCollection { 12, 10 };
        }

        TrackCanvas.Children.Add(line);
    }

    private void AddCircle(TrackPoint center, double radius, Color fill, Color outline, double outlineWidth)
    {
        var screenCenter = ToScreen(center);
        var screenRadius = radius * _scale;
        var circle = new Ellipse
        {
            Width = screenRadius * 2,
            Height = screenRadius * 2,
            Fill = new SolidColorBrush(fill),
            Stroke = new SolidColorBrush(outline),
            StrokeThickness = Math.Max(1, outlineWidth * _scale),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(circle, screenCenter.X - screenRadius);
        Canvas.SetTop(circle, screenCenter.Y - screenRadius);
        TrackCanvas.Children.Add(circle);
    }

    private void AddMarker(TrackPoint point, string text, Color color)
    {
        var markerSize = 30 * _scale;
        var screenPoint = ToScreen(point);
        var marker = new Ellipse
        {
            Width = markerSize,
            Height = markerSize,
            Fill = new SolidColorBrush(color),
            Stroke = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
            StrokeThickness = Math.Max(1, 3 * _scale),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(marker, screenPoint.X - markerSize / 2);
        Canvas.SetTop(marker, screenPoint.Y - markerSize / 2);
        TrackCanvas.Children.Add(marker);

        var label = new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
            FontWeight = FontWeights.Bold,
            FontSize = Math.Max(9, 15 * _scale),
            Width = markerSize,
            Height = markerSize,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(label, screenPoint.X - markerSize / 2);
        Canvas.SetTop(label, screenPoint.Y - markerSize / 2);
        TrackCanvas.Children.Add(label);
    }

    private static double Distance(TrackPoint first, TrackPoint second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
