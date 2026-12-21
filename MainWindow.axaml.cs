using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace TrackSim;

public partial class MainWindow : Window
{
    private const double BaseMapWidth = 1000;
    private const double BaseMapHeight = 600;

    private TrackMap _map = new(BaseMapWidth, BaseMapHeight);
    private readonly VehiclePhysics _car = new();
    private readonly FuzzyDriver _fuzzyDriver = new();
    private readonly HashSet<Key> _pressedKeys = new();
    private readonly Stopwatch _frameTimer = new();
    private readonly DispatcherTimer _simulationTimer;

    private IReadOnlyList<TrackPoint>? _currentPath;
    private SensorRay[]? _lastRays;
    private List<TrackPoint>? _draftRoad;
    private bool _isDrawingRoad;
    private bool _isSimulating;
    private double _lastFrameSeconds;
    private int _roadVersion;

    public MainWindow()
    {
        InitializeComponent();

        // Аналог CompositionTarget.Rendering в WPF: кадр симуляции ~60 FPS
        _simulationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _simulationTimer.Tick += (_, _) => OnFrame();

        ControlModeComboBox.SelectionChanged += ControlModeComboBox_SelectionChanged;
        ShowSensorsCheckBox.IsCheckedChanged += (_, _) => RefreshView();
        StartStopButton.Click += StartStopButton_Click;
        ResetCarButton.Click += ResetCarButton_Click;
        GenerateButton.Click += (_, _) => GenerateTrack("Новая дорога сгенерирована.");
        CheckButton.Click += CheckButton_Click;
        ObstacleSlider.ValueChanged += ObstacleSlider_ValueChanged;
        TrackSizeSlider.ValueChanged += TrackSizeSlider_ValueChanged;
        TrackCanvas.SizeChanged += (_, _) => RefreshView();
        TrackCanvas.WorldPointerPressed += TrackCanvas_PointerPressed;
        TrackCanvas.WorldPointerMoved += TrackCanvas_PointerMoved;
        TrackCanvas.WorldPointerReleased += TrackCanvas_PointerReleased;

        // Tunneling-обработчики — аналог PreviewKeyDown/PreviewKeyUp в WPF
        AddHandler(KeyDownEvent, Window_PreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, Window_PreviewKeyUp, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => _pressedKeys.Clear();

        GenerateTrack("Готово.");
    }

    private bool IsManualMode => ControlModeComboBox.SelectedIndex == 1;

    private void ResetCarToStart()
    {
        _car.Reset(_map.Start, _map.GetStartHeading());
        (_, _lastRays) = _fuzzyDriver.ReadSensors(_car, _map);
    }

    private void OnFrame()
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
            var forward = _pressedKeys.Contains(Key.W) || _pressedKeys.Contains(Key.Up);
            var backward = _pressedKeys.Contains(Key.S) || _pressedKeys.Contains(Key.Down);
            var left = _pressedKeys.Contains(Key.A) || _pressedKeys.Contains(Key.Left);
            var right = _pressedKeys.Contains(Key.D) || _pressedKeys.Contains(Key.Right);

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

        RefreshView();
    }
    private void StartStopButton_Click(object? sender, RoutedEventArgs e)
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
            _simulationTimer.Start();
            StartStopButton.Content = "Пауза";
            StartStopButton.Background = new SolidColorBrush(Color.FromRgb(217, 119, 6));
        }
    }

    private void StopSimulation()
    {
        _isSimulating = false;
        _frameTimer.Stop();
        _simulationTimer.Stop();
        StartStopButton.Content = "Старт";
        StartStopButton.Background = new SolidColorBrush(Color.FromRgb(2, 132, 199));
    }

    private void ResetCarButton_Click(object? sender, RoutedEventArgs e)
    {
        ResetCarToStart();
        StatusText.Text = "Автомобиль возвращён в точку А.";
        RefreshView();
    }

    private void ControlModeComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (StatusText is null) return;
        StatusText.Text = IsManualMode
            ? "Выбрано ручное управление (W/A/S/D или стрелки). Нажмите «Старт»."
            : "Выбран нечёткий автопилот. Нажмите «Старт».";
    }

    private void Window_PreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right)
        {
            _pressedKeys.Add(e.Key);
            if (IsManualMode)
            {
                e.Handled = true;
            }
        }
    }

    private void Window_PreviewKeyUp(object? sender, KeyEventArgs e)
    {
        _pressedKeys.Remove(e.Key);
    }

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
        RefreshView();
    }

    private void CheckButton_Click(object? sender, RoutedEventArgs e)
    {
        var result = _map.FindPath();
        _currentPath = result?.Points;
        StatusText.Text = result is null
            ? "Проезд невозможен: автомобиль не может пройти между А и Б, не задев препятствия или границы дороги."
            : $"Проезд возможен. Длина маршрута автомобиля — {result.Length:0} усл. ед.";
        RefreshView();
    }

    private void ObstacleSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (ObstaclePercentText is not null)
        {
            ObstaclePercentText.Text = $"{(int)e.NewValue}%";
        }
    }

    private void TrackSizeSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (TrackSizePercentText is not null)
        {
            TrackSizePercentText.Text = $"{(int)e.NewValue}%";
        }

        if (StatusText is null) return;

        GenerateTrack($"Размер трассы: {(int)e.NewValue}%. Трасса пересоздана.");
    }
    private void TrackCanvas_PointerPressed(object? sender, TrackPointerEventArgs e)
    {
        if (e.World is not { } point) return;

        switch (TrackToolComboBox.SelectedIndex)
        {
            case 0:
                if (_map.AddObstacle(point))
                    InvalidatePath("Препятствие добавлено.");
                else
                    StatusText.Text = "Препятствия можно размещать только на дорожном полотне.";
                break;
            case 1:
                if (_map.RemoveNearestObstacle(point))
                    InvalidatePath("Препятствие удалено.");
                else
                    StatusText.Text = "Рядом с указателем нет препятствия.";
                break;
            case 2:
                StopSimulation();
                _draftRoad = new List<TrackPoint> { _map.Start };
                AddDraftPoint(point);
                _currentPath = null;
                _isDrawingRoad = true;
                _roadVersion++;
                e.Pointer.Capture(TrackCanvas);
                RefreshView();
                StatusText.Text = "Ведите мышью, чтобы нарисовать дорогу от А к Б. Отпустите кнопку — дорога подключится к Б.";
                break;
            case 3:
                if (_map.MoveStart(point))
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
                if (_map.MoveFinish(point))
                {
                    _roadVersion++;
                    InvalidatePath("Точка Б перемещена.");
                }
                else
                    StatusText.Text = "Точки А и Б должны находиться на расстоянии друг от друга.";
                break;
        }
    }

    private void TrackCanvas_PointerMoved(object? sender, TrackPointerEventArgs e)
    {
        if (!_isDrawingRoad || !e.IsLeftButton) return;

        if (e.World is { } point && AddDraftPoint(point))
        {
            RefreshView();
        }
    }

    private void TrackCanvas_PointerReleased(object? sender, TrackPointerEventArgs e)
    {
        if (_isDrawingRoad && _draftRoad is not null)
        {
            _map.SetRoad(_draftRoad.Skip(1));
            _roadVersion++;
            _draftRoad = null;
            _isDrawingRoad = false;
            e.Pointer.Capture(null);
            ResetCarToStart();
            InvalidatePath("Дорога обновлена. Если прямой путь к Б пересекал нарисованное — хвост дороги обрезан до свободного соединения.");
        }
    }

    /// <summary>
    /// Добавляет точку в черновик. Во время рисования НЕ проверяет
    /// пересечения с уже нарисованным — рисование свободное. Проверки
    /// выполняются только при отпускании мыши, в BuildRoadPoints.
    /// </summary>
    private bool AddDraftPoint(TrackPoint point)
    {
        point = _map.ClampToMap(point);
        if (_draftRoad is null) return false;

        // Слишком близко к последней точке — дребезг мыши, молча игнорируем
        if (TrackMap.Distance(_draftRoad[^1], point) < 8) return false;

        // Точки вплотную к А/Б не добавляем: соединение с Б делается
        // автоматически при отпускании, а промежуточная точка у Б создала бы петлю
        if (TrackMap.Distance(_map.Start, point) < 8 ||
            TrackMap.Distance(_map.Finish, point) < 8)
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
        RefreshView();
    }

    /// <summary>
    /// Передаёт актуальное состояние симуляции в TrackView и перерисовывает полотно.
    /// </summary>
    private void RefreshView()
    {
        TrackCanvas.Map = _map;
        TrackCanvas.Car = _car;
        TrackCanvas.Rays = _lastRays;
        TrackCanvas.Path = _currentPath;
        TrackCanvas.ShowSensors = ShowSensorsCheckBox.IsChecked == true;
        TrackCanvas.RoadVersion = _roadVersion;
        // Предпросмотр во время рисования: все нарисованные точки, без проверок
        // пересечений, без принудительного подключения к Б и без обрезки.
        TrackCanvas.CenterlineOverride = _draftRoad is null
            ? null
            : _map.BuildDraftPreview(_draftRoad.Skip(1));
        TrackCanvas.InvalidateVisual();
    }
}