using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WpfApp1;

public partial class MainWindow : Window
{
    private const double BaseMapWidth = 1000;
    private const double BaseMapHeight = 600;

    private TrackMap _map = new(BaseMapWidth, BaseMapHeight);
    private readonly VehiclePhysics _car = new();
    private readonly FuzzyDriver _fuzzyDriver = new();
    private readonly HashSet<Key> _pressedKeys = new();
    private readonly Stopwatch _frameTimer = new();

    private IReadOnlyList<TrackPoint>? _currentPath;
    private SensorRay[]? _lastRays;
    private List<TrackPoint>? _draftRoad;
    private bool _isDrawingRoad;
    private bool _isSimulating;
    private double _lastFrameSeconds;
    private double _scale;
    private double _offsetX;
    private double _offsetY;

    // Кэш геометрии дороги: пересчёт краёв с обрезкой петель дорог (O(n²)),
    // поэтому выполняем его только при изменении дороги, а не каждый кадр
    private int _roadVersion;
    private int _cachedRoadVersion = -1;
    private IReadOnlyList<TrackPoint>? _cachedCenterline;
    private IReadOnlyList<TrackPoint>? _cachedEdgeLeft;
    private IReadOnlyList<TrackPoint>? _cachedEdgeRight;

    public MainWindow()
    {
        InitializeComponent();
        GenerateTrack("Готово.");

        Loaded += (_, _) => DrawMap();
        CompositionTarget.Rendering += OnRendering;
    }

    private bool IsManualMode => ControlModeComboBox?.SelectedIndex == 1;

    private void ResetCarToStart()
    {
        _car.Reset(_map.Start, _map.GetStartHeading());
        (_, _lastRays) = _fuzzyDriver.ReadSensors(_car, _map);
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_isSimulating) return;

        var now = _frameTimer.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _lastFrameSeconds, 0.0, 0.05);
        _lastFrameSeconds = now;

        var (sensorData, rays) = _fuzzyDriver.ReadSensors(_car, _map);
        _lastRays = rays;

        double targetSpeed;
        double targetSteer;

        if (IsManualMode)
        {
            var forward = Keyboard.IsKeyDown(Key.W) || Keyboard.IsKeyDown(Key.Up) || _pressedKeys.Contains(Key.W) || _pressedKeys.Contains(Key.Up);
            var backward = Keyboard.IsKeyDown(Key.S) || Keyboard.IsKeyDown(Key.Down) || _pressedKeys.Contains(Key.S) || _pressedKeys.Contains(Key.Down);
            var left = Keyboard.IsKeyDown(Key.A) || Keyboard.IsKeyDown(Key.Left) || _pressedKeys.Contains(Key.A) || _pressedKeys.Contains(Key.Left);
            var right = Keyboard.IsKeyDown(Key.D) || Keyboard.IsKeyDown(Key.Right) || _pressedKeys.Contains(Key.D) || _pressedKeys.Contains(Key.Right);

            targetSpeed = forward ? VehiclePhysics.MaxSpeed : (backward ? VehiclePhysics.ReverseSpeed : 0.0);
            targetSteer = (right ? 1.0 : 0.0) - (left ? 1.0 : 0.0);
        }
        else
        {
            (targetSpeed, targetSteer) = _fuzzyDriver.ComputeControl(sensorData);
        }

        _car.Update(dt, targetSpeed, targetSteer, _map);

        Debug.WriteLine(
    $"Heading={_car.Heading:F3}, " +
    $"SteerAngle={_car.SteerAngle * 180 / Math.PI:F1}°, " +
    $"Speed={_car.Speed:F1}");

        if (_car.IsFinished && !IsManualMode)
        {
            StopSimulation();
            StatusText.Text = "Автопилот успешно достиг точки Б!";
        }
        else
        {
            var steerDeg = _car.SteerAngle * 180.0 / Math.PI;
            var collisionLabel = _car.IsColliding ? " | ВНИМАНИЕ: СТОЛКНОВЕНИЕ!" : "";
            StatusText.Text = $"Скорость: {_car.Speed:0} | Поворот колёс: {steerDeg:+0.0;-0.0;0.0}°{collisionLabel}";
        }

        DrawMap();
    }

    private void StartStopButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isSimulating)
        {
            StopSimulation();
            StatusText.Text = "Симуляция на паузе.";
        }
        else
        {
            _isSimulating = true;
            _frameTimer.Restart();
            _lastFrameSeconds = 0;
            StartStopButton.Content = "Пауза";
            StartStopButton.Background = new SolidColorBrush(Color.FromRgb(217, 119, 6));
        }
    }

    private void StopSimulation()
    {
        _isSimulating = false;
        _frameTimer.Stop();
        StartStopButton.Content = "Старт";
        StartStopButton.Background = new SolidColorBrush(Color.FromRgb(2, 132, 199));
    }

    private void ResetCarButton_Click(object sender, RoutedEventArgs e)
    {
        ResetCarToStart();
        StatusText.Text = "Автомобиль возвращён в точку А.";
        DrawMap();
    }

    private void ControlModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StatusText is null) return;
        StatusText.Text = IsManualMode
            ? "Выбрано ручное управление (W/A/S/D или стрелки). Нажмите «Старт»."
            : "Выбран нечёткий автопилот. Нажмите «Старт».";
    }

    private void ShowSensorsCheckBox_Changed(object sender, RoutedEventArgs e) => DrawMap();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right)
        {
            _pressedKeys.Add(e.Key);
            if (IsManualMode)
            {
                e.Handled = true; // Чтобы стрелки не переключали элементы в ComboBox
            }
        }
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        _pressedKeys.Remove(e.Key);
    }

    private void GenerateButton_Click(object sender, RoutedEventArgs e) =>
        GenerateTrack("Новая дорога сгенерирована.");

    private void GenerateTrack(string message)
    {
        StopSimulation();
        _draftRoad = null;
        _isDrawingRoad = false;
        var sizeScale = TrackSizeSlider.Value / 100.0;
        _map = new TrackMap(BaseMapWidth * sizeScale, BaseMapHeight * sizeScale);
        _map.Generate((int)ObstacleSlider.Value, Random.Shared);
        _roadVersion++;
        _currentPath = null;
        ResetCarToStart();
        StatusText.Text = message;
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

    private void TrackSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TrackSizePercentText is not null)
        {
            TrackSizePercentText.Text = $"{(int)e.NewValue}%";
        }

        if (StatusText is null) return; // Окно ещё инициализируется

        GenerateTrack($"Размер трассы: {(int)e.NewValue}%. Трасса пересоздана.");
    }

    private void TrackCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawMap();

    private void TrackCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var point = ToWorld(e.GetPosition(TrackCanvas));
        if (point is null) return;

        switch (TrackToolComboBox.SelectedIndex)
        {
            case 0:
                if (_map.AddObstacle(point.Value))
                    InvalidatePath("Препятствие добавлено.");
                else
                    StatusText.Text = "Препятствия можно размещать только на дорожном полотне.";
                break;
            case 1:
                if (_map.RemoveNearestObstacle(point.Value))
                    InvalidatePath("Препятствие удалено.");
                else
                    StatusText.Text = "Рядом с указателем нет препятствия.";
                break;
            case 2:
                StopSimulation();
                _draftRoad = new List<TrackPoint> { _map.Start };
                AddDraftPoint(point.Value);
                _currentPath = null;
                _isDrawingRoad = true;
                _roadVersion++;
                TrackCanvas.CaptureMouse();
                DrawMap();
                StatusText.Text = "Ведите мышью, чтобы нарисовать дорогу от А к Б.";
                break;
            case 3:
                if (_map.MoveStart(point.Value))
                {
                    _roadVersion++;
                    ResetCarToStart();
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
                    _roadVersion++;
                    InvalidatePath("Точка Б перемещена.");
                }
                else
                    StatusText.Text = "Точки А и Б должны находиться на расстоянии друг от друга.";
                break;
        }
    }

    private void TrackCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDrawingRoad || e.LeftButton != MouseButtonState.Pressed) return;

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
            _roadVersion++;
            _draftRoad = null;
            _isDrawingRoad = false;
            TrackCanvas.ReleaseMouseCapture();
            ResetCarToStart();
            InvalidatePath("Дорога обновлена: острые углы сглажены, пересечения границ устранены.");
        }
    }

    private bool AddDraftPoint(TrackPoint point)
    {
        // Ограничиваем точку картой сразу, чтобы полотно не выходило
        // за границы ещё во время рисования, и запрещаем самопересечения
        point = _map.ClampToMap(point);
        if (_draftRoad is null || TrackMap.Distance(_draftRoad[^1], point) < 8 ||
            TrackMap.Distance(_map.Start, point) < 8 || TrackMap.Distance(_map.Finish, point) < 8 ||
            !TrackMap.CanAppendRoadPoint(_draftRoad, point))
        {
            return false;
        }

        _draftRoad.Add(point);
        _roadVersion++;
        return true;
    }

    private void InvalidatePath(string message)
    {
        _currentPath = null;
        (_, _lastRays) = _fuzzyDriver.ReadSensors(_car, _map);
        StatusText.Text = message;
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

        if (_cachedRoadVersion != _roadVersion || _cachedCenterline is null)
        {
            _cachedCenterline = GetDisplayedCenterline();
            _cachedEdgeLeft = TrackMap.GetRoadEdge(_cachedCenterline, -1);
            _cachedEdgeRight = TrackMap.GetRoadEdge(_cachedCenterline, 1);
            _cachedRoadVersion = _roadVersion;
        }

        var centerline = _cachedCenterline;
        AddPolyline(centerline, Color.FromRgb(55, 65, 81), TrackMap.RoadWidth);
        AddPolyline(_cachedEdgeLeft!, Color.FromRgb(226, 232, 240), 4);
        AddPolyline(_cachedEdgeRight!, Color.FromRgb(226, 232, 240), 4);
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
        if (ShowSensorsCheckBox?.IsChecked == true && _lastRays is not null)
        {
            DrawSensors(_lastRays);
        }
        DrawCar();
    }
    private void DrawSensors(SensorRay[] rays)
    {
        foreach (var ray in rays)
        {
            var isHit = ray.NormalizedDistance < 0.99; // Реальное попадание в препятствие или борт
            var isClose = ray.NormalizedDistance < 0.35;
            var rayColor = isClose
                ? Color.FromArgb(190, 248, 113, 113)
                : Color.FromArgb(140, 56, 189, 248);

            var line = new Line
            {
                X1 = ToScreen(ray.Start).X,
                Y1 = ToScreen(ray.Start).Y,
                X2 = ToScreen(ray.End).X,
                Y2 = ToScreen(ray.End).Y,
                Stroke = new SolidColorBrush(rayColor),
                StrokeThickness = Math.Max(1, 1.8 * _scale),
                StrokeDashArray = new DoubleCollection { 4, 3 },
                IsHitTestVisible = false
            };
            TrackCanvas.Children.Add(line);

            // Точку на конце луча рисуем только если луч реально упёрся в границу или препятствие
            if (isHit)
            {
                AddCircle(ray.End, 3.0, rayColor, Colors.Transparent, 0);
            }
        }
    }
    private void DrawCar()
    {
        // 1. Отрисовка 4 колёс (передние визуально поворачиваются на SteerAngle)
        const double wheelLength = 10.0;
        const double wheelWidth = 4.5;
        foreach (var (center, angle, isFront) in _car.GetWheels())
        {
            var screenCenter = ToScreen(center);
            var wheelRect = new Rectangle
            {
                Width = wheelLength * _scale,
                Height = wheelWidth * _scale,
                RadiusX = 1.5 * _scale,
                RadiusY = 1.5 * _scale,
                Fill = new SolidColorBrush(isFront ? Color.FromRgb(248, 250, 252) : Color.FromRgb(30, 41, 59)),
                Stroke = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                StrokeThickness = Math.Max(1, 1.2 * _scale),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(angle * 180.0 / Math.PI),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(wheelRect, screenCenter.X - wheelRect.Width / 2);
            Canvas.SetTop(wheelRect, screenCenter.Y - wheelRect.Height / 2);
            TrackCanvas.Children.Add(wheelRect);
        }
        // 2. Отрисовка кузова автомобиля (с подсветкой коллизии)
        var carCenter = ToScreen(_car.Position);
        var bodyFill = _car.IsColliding
        ? Color.FromRgb(239, 68, 68)   // Ярко-красный при столкновении
        : Color.FromRgb(59, 130, 246); // Синий в норме
        var bodyStroke = _car.IsColliding
        ? Color.FromRgb(254, 202, 202)
        : Color.FromRgb(15, 23, 42);
        var body = new Rectangle
        {
            Width = VehiclePhysics.Length * _scale,
            Height = VehiclePhysics.Width * _scale,
            RadiusX = 6 * _scale,
            RadiusY = 6 * _scale,
            Fill = new SolidColorBrush(bodyFill),
            Stroke = new SolidColorBrush(bodyStroke),
            StrokeThickness = Math.Max(1.5, (_car.IsColliding ? 3.5 : 2.0) * _scale),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(_car.Heading * 180.0 / Math.PI),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(body, carCenter.X - body.Width / 2);
        Canvas.SetTop(body, carCenter.Y - body.Height / 2);
        TrackCanvas.Children.Add(body);
        // 3. Лобовое стекло (показывает, где перед у машины)
        var windshieldOffset = new TrackPoint(
        _car.Position.X + Math.Cos(_car.Heading) * (VehiclePhysics.Length * 0.2),
        _car.Position.Y + Math.Sin(_car.Heading) * (VehiclePhysics.Length * 0.2));
        var wsCenter = ToScreen(windshieldOffset);
        var windshield = new Rectangle
        {
            Width = 9 * _scale,
            Height = (VehiclePhysics.Width - 7) * _scale,
            RadiusX = 2 * _scale,
            RadiusY = 2 * _scale,
            Fill = new SolidColorBrush(Color.FromRgb(186, 230, 253)),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(_car.Heading * 180.0 / Math.PI),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(windshield, wsCenter.X - windshield.Width / 2);
        Canvas.SetTop(windshield, wsCenter.Y - windshield.Height / 2);
        TrackCanvas.Children.Add(windshield);
    }
    private IReadOnlyList<TrackPoint> GetDisplayedCenterline()
    {
        if (_draftRoad is null)
        {
            return _map.Centerline;
        }

        // Предпросмотр во время рисования строится той же сглаженной
        // геометрией (минимальный радиус, безопасное замыкание к Б),
        // что и финальная дорога — без изломов и петель на границах
        return _map.BuildRoadPoints(_draftRoad.Skip(1));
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

}