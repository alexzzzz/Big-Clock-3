using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;

namespace BigClock;

// Wayfinder #5 + #6: полноэкранный immersive (sensorLandscape, KeepScreenOn, WindowInsetsControllerCompat)
// + тикер Handler.postAtTime, выровненный к секунде (ЧЧ:ММ раз в минуту, ':' 500 мс).
// Детали см. docs/decisions/05-fullscreen.md и docs/decisions/06-ticker.md
// ADR-0002: HSL-жесты — H по горизонтали, L по вертикали, Axis Lock, Dead Zone, SharedPreferences.
[Activity(
    Label = "Big Clock",
    Theme = "@android:style/Theme.Black.NoTitleBar",
    MainLauncher = true,
    Exported = true,
    Icon = "@mipmap/ic_launcher",
    RoundIcon = "@mipmap/ic_launcher_round",
    LaunchMode = LaunchMode.SingleInstance,
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation
                         | ConfigChanges.ScreenSize
                         | ConfigChanges.ScreenLayout
                         | ConfigChanges.SmallestScreenSize
                         | ConfigChanges.Density
                         | ConfigChanges.KeyboardHidden
                         | ConfigChanges.Keyboard)]
public sealed class BigClockActivity : Activity
{
    TextView? clockText;
    TextView? colonText;
    ClockTicker? ticker;
    Handler? mainHandler;

    // ADR-0002: состояние цвета
    float currentH = ClockColor.DefaultH;
    float currentL = ClockColor.DefaultL;
    ISharedPreferences? colorPrefs;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // #5 fullscreen
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        WindowCompat.SetDecorFitsSystemWindows(Window, false);
        if (Build.VERSION.SdkInt >= BuildVersionCodes.P)
        {
            Window.Attributes!.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
        }

        SetContentView(Resource.Layout.activity_big_clock);
        clockText = FindViewById<TextView>(Resource.Id.clockText);
        colonText = FindViewById<TextView>(Resource.Id.colonText);

        HideSystemBars();

        var root = FindViewById<View>(Android.Resource.Id.Content)!;
        ViewCompat.SetOnApplyWindowInsetsListener(root, new InsetsListener());

        // ADR-0002: загрузка цвета до первого кадра
        colorPrefs = GetSharedPreferences(ClockColor.PrefsName, FileCreationMode.Private);
        if (colorPrefs != null && colorPrefs.Contains(ClockColor.KeyH) && colorPrefs.Contains(ClockColor.KeyL))
        {
            currentH = colorPrefs.GetFloat(ClockColor.KeyH, ClockColor.DefaultH);
            currentL = colorPrefs.GetFloat(ClockColor.KeyL, ClockColor.DefaultL);
            currentL = Math.Clamp(currentL, ClockColor.MinL, ClockColor.MaxL);
            currentH %= 360f;
            if (currentH < 0) currentH += 360f;
        }
        ApplyClockColor(currentH, currentL);

        // ADR-0002: жест на root — ловит всю площадь
        var touchSlop = ViewConfiguration.Get(this)!.ScaledTouchSlop;
        var deadZonePx = (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, 24f, Resources!.DisplayMetrics);
        root.SetOnTouchListener(new HslGestureListener(this, touchSlop, deadZonePx));

        // Максимальное заполнение: ручной подбор размера шрифта, чтобы текст 88 88
        // с 50% пробелом полностью вписывался без пустых полей.
        // Двоеточие — отдельный overlay, занимает половину ширины и рисуется поверх.
        if (clockText != null)
        {
            clockText.ViewTreeObserver.GlobalLayout += (_, _) => MaximizeClockTextSize();
            clockText.Post(MaximizeClockTextSize);
        }

        mainHandler = new Handler(Looper.MainLooper!);
        if (clockText != null)
        {
            ticker = new ClockTicker(clockText, colonText, mainHandler);
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus) HideSystemBars();
    }

    protected override void OnResume()
    {
        base.OnResume();
        HideSystemBars();
        // #6 ticker стартует здесь, снимается в OnPause — экономия в фоне/Doze
        ticker?.Start(this);
    }

    protected override void OnPause()
    {
        ticker?.Stop();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        if (ticker != null && mainHandler != null)
        {
            ticker.Release(this);
        }
        base.OnDestroy();
    }

    void ApplyClockColor(float h, float l)
    {
        var color = ClockColor.FromHL(h, l);
        clockText?.SetTextColor(color);
        colonText?.SetTextColor(color);
    }

    void MaximizeClockTextSize()
    {
        if (clockText == null) return;
        int availW = clockText.Width;
        int availH = clockText.Height;
        if (availW <= 0 || availH <= 0)
        {
            var dm = Resources?.DisplayMetrics;
            if (dm == null) return;
            availW = dm.WidthPixels;
            availH = dm.HeightPixels;
        }
        availW = (int)(availW * 0.995f);
        availH = (int)(availH * 0.995f);
        if (availW <= 0 || availH <= 0) return;

        var paint = new Android.Text.TextPaint(clockText.Paint);
        float low = 10f, high = 4000f, best = low;
        for (int i = 0; i < 22; i++)
        {
            float mid = (low + high) / 2f;
            paint.TextSize = mid;
            // Ширина с 50% пробелом: HH + 0.5*space + MM, двоеточие overlay не учитывается (0 ширины)
            float wHH = paint.MeasureText("88");
            float wSpace = paint.MeasureText(" ");
            float wMM = paint.MeasureText("88");
            float w = wHH + wSpace * 0.5f + wMM;
            var fm = paint.GetFontMetrics();
            float h = fm != null ? Math.Abs(fm.Ascent) + Math.Abs(fm.Descent) : mid;
            if (w <= availW && h <= availH)
            {
                best = mid;
                low = mid;
            }
            else high = mid;
        }
        clockText.SetTextSize(ComplexUnitType.Px, best);
        colonText?.SetTextSize(ComplexUnitType.Px, best);
    }

    void HideSystemBars()
    {
        var controller = WindowCompat.GetInsetsController(Window!, Window.DecorView);
        if (controller == null) return;
        controller.Hide(WindowInsetsCompat.Type.SystemBars());
        controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
    }

    sealed class InsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat? OnApplyWindowInsets(View? v, WindowInsetsCompat? insets)
        {
            // Часы не заходят за вырез: применяем safe-padding от DisplayCutout
            // (и системных баров, если вдруг видны) к root — clockText/colonText
            // (1.0×1.0 контейнер) автоматически сжимаются, Maximize подбирает размер
            // уже внутри безопасной зоны. Фон остаётся чёрным на весь экран.
            if (v != null && insets != null)
            {
                var safe = insets.GetInsets(
                    WindowInsetsCompat.Type.DisplayCutout()
                    | WindowInsetsCompat.Type.SystemBars());
                v.SetPadding(safe.Left, safe.Top, safe.Right, safe.Bottom);
            }
            return WindowInsetsCompat.Consumed;
        }
    }

    sealed class HslGestureListener : Java.Lang.Object, View.IOnTouchListener
    {
        readonly BigClockActivity host;
        readonly int touchSlop;
        readonly int deadZonePx;

        float downX;
        float downY;
        float startH;
        float startL;
        bool active;
        bool locked;
        bool isHorizontal;

        public HslGestureListener(BigClockActivity host, int touchSlop, int deadZonePx)
        {
            this.host = host;
            this.touchSlop = touchSlop;
            this.deadZonePx = deadZonePx;
        }

        public bool OnTouch(View? v, MotionEvent? e)
        {
            if (v == null || e == null) return false;

            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                {
                    // Один палец, проверяем Dead Zone 24dp
                    float x = e.GetX();
                    float y = e.GetY();
                    if (x < deadZonePx || x > v.Width - deadZonePx
                        || y < deadZonePx || y > v.Height - deadZonePx)
                    {
                        active = false;
                        locked = false;
                        return false; // отдаём системе для TransientBarsBySwipe
                    }
                    downX = x;
                    downY = y;
                    startH = host.currentH;
                    startL = host.currentL;
                    active = true;
                    locked = false;
                    return true;
                }
                case MotionEventActions.Move:
                {
                    if (!active) return false;
                    // Игнорируем мультитач — берём только pointer 0
                    if (e.PointerCount != 1) return true;

                    float x = e.GetX();
                    float y = e.GetY();
                    float dx = x - downX;
                    float dy = y - downY;

                    if (!locked)
                    {
                        float dist = MathF.Sqrt(dx * dx + dy * dy);
                        if (dist < touchSlop) return true; // ещё не жест
                        isHorizontal = Math.Abs(dx) > Math.Abs(dy);
                        locked = true;
                    }

                    if (isHorizontal)
                    {
                        var dm = host.Resources?.DisplayMetrics;
                        float w = v.Width > 0 ? v.Width : dm?.WidthPixels ?? 1080;
                        host.currentH = ClockColor.MapHue(startH, dx, w);
                    }
                    else
                    {
                        var dm = host.Resources?.DisplayMetrics;
                        float h = v.Height > 0 ? v.Height : dm?.HeightPixels ?? 1920;
                        host.currentL = ClockColor.MapLightness(startL, dy, h);
                    }
                    host.ApplyClockColor(host.currentH, host.currentL);
                    return true;
                }
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                {
                    if (!active) return false;
                    bool wasLocked = locked;
                    active = false;
                    locked = false;
                    if (wasLocked)
                    {
                        // Запись только на ACTION_UP — экономия I/O
                        var prefs = host.colorPrefs;
                        if (prefs != null)
                        {
                            prefs.Edit()!
                                .PutFloat(ClockColor.KeyH, host.currentH)
                                .PutFloat(ClockColor.KeyL, host.currentL)
                                .Apply();
                        }
                    }
                    return wasLocked;
                }
                case MotionEventActions.PointerDown:
                    // Второй палец — игнорируем, не меняем состояние
                    return active;
                default:
                    return active;
            }
        }
    }
}
