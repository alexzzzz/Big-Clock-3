using Android.Content;
using Android.OS;
using Android.Text;
using Android.Text.Style;
using Android.Widget;

namespace BigClock;

/// <summary>
/// Выделенный компонент тикера для Big Clock (Wayfinder #6).
/// Отвечает за: выравнивание к следующей секунде, обновление ЧЧ:ММ раз в минуту,
/// мигание ':' каждые 500 мс, обработку TIME_CHANGED / TIMEZONE_CHANGED / TIME_TICK.
/// Использование: создать в BigClockActivity, вызывать Start() в OnResume и Stop() в OnPause.
/// </summary>
public sealed class ClockTicker : Java.Lang.Object
{
    readonly TextView clockText;
    readonly TextView? colonText;
    readonly Handler handler;
    readonly Action<string> log;

    Java.Lang.IRunnable? alignRunnable;
    Java.Lang.IRunnable? colonRunnable;
    Java.Lang.IRunnable? minuteRunnable;
    BroadcastReceiver? timeReceiver;
    Context? receiverContext;
    bool colonVisible = true;
    bool isRunning;

    public ClockTicker(TextView clockText, TextView? colonText, Handler handler, Action<string>? log = null)
    {
        this.clockText = clockText;
        this.colonText = colonText;
        this.handler = handler;
        this.log = log ?? (_ => { });
    }

    // Совместимость со старым вызовом (colon overlay отсутствует)
    public ClockTicker(TextView clockText, Handler handler, Action<string>? log = null)
        : this(clockText, null, handler, log) { }

    public void Start(Context context)
    {
        if (isRunning) Stop();
        isRunning = true;

        UpdateClock();
        var now = SystemClock.UptimeMillis();
        colonVisible = (now % 1000) < 500;
        ApplyColon();

        var delayToNextSecond = 1000 - (now % 1000);
        log($"ClockTicker.Start delayToNextSecond={delayToNextSecond}ms");

        alignRunnable = new Runnable(() =>
        {
            if (!isRunning) return;
            colonVisible = true;
            ApplyColon();

            colonRunnable = new Runnable(() =>
            {
                colonVisible = !colonVisible;
                ApplyColon();
                if (isRunning) handler.PostDelayed(colonRunnable!, 500);
            });
            handler.PostDelayed(colonRunnable!, 500);

            ScheduleMinuteTick();
        });
        handler.PostDelayed(alignRunnable!, delayToNextSecond);

        RegisterReceivers(context);
    }

    public void Stop()
    {
        isRunning = false;
        if (alignRunnable != null) handler.RemoveCallbacks(alignRunnable);
        if (colonRunnable != null) handler.RemoveCallbacks(colonRunnable);
        if (minuteRunnable != null) handler.RemoveCallbacks(minuteRunnable);
        alignRunnable = null;
        colonRunnable = null;
        minuteRunnable = null;
        UnregisterReceivers();
    }

    public void Release(Context context)
    {
        Stop();
        // Stop уже снял receiver через сохранённый контекст; пробуем также с переданным на случай расхождения
        if (timeReceiver != null)
        {
            try { context.UnregisterReceiver(timeReceiver); } catch { /* уже снят */ }
            timeReceiver = null;
            receiverContext = null;
        }
    }

    void ScheduleMinuteTick()
    {
        var nowWall = Java.Lang.JavaSystem.CurrentTimeMillis();
        var delayToNextMinute = 60000 - (nowWall % 60000);
        log($"scheduleMinuteTick delay={delayToNextMinute}ms wall={nowWall}");

        minuteRunnable = new Runnable(() =>
        {
            UpdateClock();
            ScheduleMinuteTick();
        });
        // Выравнивание к монотонному времени, чтобы не дрейфовать
        handler.PostAtTime(minuteRunnable!, SystemClock.UptimeMillis() + delayToNextMinute);
    }

    void UpdateClock()
    {
        var now = DateTime.Now;
        var hh = now.Hour.ToString("D2");
        var mm = now.Minute.ToString("D2");
        // Между HH и MM — сжатый до 50% пробел, двоеточие рисуется overlay
        var raw = $"{hh} {mm}";
        var span = new SpannableString(raw);
        span.SetSpan(new ScaleXSpan(0.5f), 2, 3, SpanTypes.ExclusiveExclusive);
        clockText.SetText(span, TextView.BufferType.Spannable);
        ApplyColon();
    }

    void ApplyColon()
    {
        if (colonText != null)
        {
            // Overlay-режим: двоеточие занимает половину обычной ширины за счёт
            // узкого пробела (0.5) + наложения, здесь управляем только видимостью
            colonText.Alpha = colonVisible ? 1f : 0f;
            return;
        }
        // Fallback: один TextView с ':' внутри (если colon overlay отсутствует)
        var text = clockText.Text;
        if (string.IsNullOrEmpty(text) || text.Length < 5) return;
        var span = new SpannableString(text);
        var color = colonVisible ? Android.Graphics.Color.White : Android.Graphics.Color.Transparent;
        span.SetSpan(new ForegroundColorSpan(color), 2, 3, SpanTypes.ExclusiveExclusive);
        clockText.SetText(span, TextView.BufferType.Spannable);
    }

    void RegisterReceivers(Context context)
    {
        // Не допускаем утечку: снимаем предыдущий receiver перед новой регистрацией
        UnregisterReceivers();

        var filter = new IntentFilter();
        filter.AddAction(Intent.ActionTimeChanged);
        filter.AddAction(Intent.ActionTimezoneChanged);
        filter.AddAction(Intent.ActionTimeTick);

        timeReceiver = new TimeChangeReceiver(this);
        receiverContext = context;
        context.RegisterReceiver(timeReceiver, filter);
    }

    void UnregisterReceivers()
    {
        if (timeReceiver != null && receiverContext != null)
        {
            try { receiverContext.UnregisterReceiver(timeReceiver); } catch { /* уже снят */ }
        }
        else if (timeReceiver != null)
        {
            // fallback: пробуем снять без контекста
            try { /* нет контекста — пропускаем */ } catch { }
        }
        timeReceiver = null;
        receiverContext = null;
    }

    void Restart()
    {
        // Перезапуск с повторным выравниванием — используется при TIME_CHANGED / TIMEZONE_CHANGED
        var ctx = clockText.Context;
        Stop();
        // Небольшая задержка, чтобы система успела обновить DateTime.Now
        handler.PostDelayed(() => { if (ctx != null) Start(ctx); }, 200);
    }

    internal void HandleTimeTick()
    {
        // TIME_TICK — достаточно обновить ЧЧ:ММ без перезапуска colon-мигания
        // Перезапуск colon каждые 60с давал заметный glitch и в связке с утечкой receiver ускорял мерцание
        if (!isRunning) return;
        UpdateClock();
    }

    sealed class TimeChangeReceiver : BroadcastReceiver
    {
        readonly ClockTicker parent;
        public TimeChangeReceiver(ClockTicker parent) => this.parent = parent;
        public override void OnReceive(Context? context, Intent? intent)
        {
            var action = intent?.Action;
            parent.log($"OnReceive {action}");
            if (action == Intent.ActionTimeTick)
            {
                parent.HandleTimeTick();
                return;
            }
            parent.Restart();
        }
    }

    sealed class Runnable : Java.Lang.Object, Java.Lang.IRunnable
    {
        readonly Action action;
        public Runnable(Action action) => this.action = action;
        public void Run() => action();
    }
}
