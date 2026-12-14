using StandChillow.Bot.Contracts;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace StandChillow.Bot;

/// <summary>
/// Заявки «подтверди вход с нового IP»: рассылка владельцу и кнопки «да/нет».
/// </summary>
/// <remarks>
/// <para>
/// Сервер не умеет писать в Telegram сам, поэтому бот опрашивает панель раз в две
/// секунды. Отправленные заявки бот отмечает на сервере — иначе одно и то же
/// сообщение уходило бы на каждом круге.
/// </para>
/// <para>
/// Нажатие проверяет сервер: он сверяет Telegram ID нажавшего с привязкой аккаунта.
/// Бот только передаёт ID, подделать его из callback нельзя.
/// </para>
/// </remarks>
public sealed partial class TelegramBot
{
    private static readonly TimeSpan ApprovalPollInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Свой срок на одну отправку. Библиотека ждёт ответ до общего таймаута клиента
    /// (100 с), а через прокси мёртвое соединение может висеть и дольше: заявка
    /// «приходит через пять минут» вместо секунд. 15 с хватает с запасом, и на
    /// таймауте отправка повторяется на следующем круге.
    /// </summary>
    private static readonly TimeSpan ApprovalSendTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Если цикл не просыпался дольше — пишем в лог: молчаливое зависание видно сразу.</summary>
    private static readonly TimeSpan ApprovalStallWarn = TimeSpan.FromSeconds(60);

    private long _approvalLoopTicksUtc = DateTime.UtcNow.Ticks;
    private long _noTgLoggedPlayerId;
    private DateTime _noTgLoggedUtc = DateTime.MinValue;

    private async Task ApprovalLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var pending = await _panel.GetPendingApprovalsAsync(ct);
                foreach (var item in pending.Approvals)
                {
                    // Сервер знает привязку даже тогда, когда база бота её потеряла
                    // (например, привязка сделана на сайте). Своя база — запасной путь.
                    var tgId = item.TgId > 0
                        ? item.TgId
                        : _store.FindByPlayer(item.PlayerId)?.TelegramId ?? 0;
                    if (tgId <= 0)
                    {
                        // Первый круг после чистки заявок сыпал этой строкой каждые 2 с.
                        // Пишем ту же мысль не чаще раза в минуту на игрока.
                        var nowNoTg = DateTime.UtcNow;
                        if (_noTgLoggedPlayerId != item.PlayerId
                            || nowNoTg - _noTgLoggedUtc >= TimeSpan.FromMinutes(1))
                        {
                            _noTgLoggedPlayerId = item.PlayerId;
                            _noTgLoggedUtc = nowNoTg;
                            Log($"заявка ID {item.PlayerId}: не знаю Telegram — отправлять некуда");
                        }
                        continue;
                    }

                    try
                    {
                        var keyboard = new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData(
                                    "✅ Да, это я", "apr:" + item.Token),
                                InlineKeyboardButton.WithCallbackData(
                                    "❌ Нет", "den:" + item.Token),
                            },
                        });

                        await _limiter.WaitAsync(tgId, false, ct);

                        // Срок только на этот запрос: общий таймаут клиента трогать
                        // нельзя, он же служит таймаутом long polling для GetUpdates.
                        using var sendCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        sendCts.CancelAfter(ApprovalSendTimeout);

                        Log($"заявка ID {item.PlayerId} {item.Ip}: отправляю");
                        await _bot.SendMessage(
                            tgId,
                            BuildApprovalText(item),
                            replyMarkup: keyboard,
                            cancellationToken: sendCts.Token);

                        await _panel.MarkApprovalSentAsync(item.Token, ct);
                        var took = item.CreatedUtcMs > 0
                            ? (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - item.CreatedUtcMs) / 1000.0
                            : -1;
                        Log(took >= 0
                            ? $"заявка на вход: ID {item.PlayerId} {item.Ip} — отправлена " +
                              $"за {took:0.0} с от создания"
                            : $"заявка на вход: ID {item.PlayerId} {item.Ip} — отправлена");
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        // Свой срок вышел: соединение через прокси умерло молча.
                        // Не отмечаем отправку — повторим на следующем круге.
                        Log($"заявка ID {item.PlayerId}: Telegram не ответил за " +
                            $"{ApprovalSendTimeout.TotalSeconds:0} с — повторю");
                    }
                    catch (ApiRequestException ex)
                    {
                        // Заблокировал бота или чат недоступен: не отмечаем, попробуем позже.
                        Log($"заявка ID {item.PlayerId}: не отправил ({ex.Message})");
                    }
                    catch (RequestException ex)
                    {
                        // Сеть/прокси: таймаут, обрыв TLS, Bad Gateway от прокси.
                        Log($"заявка ID {item.PlayerId}: Telegram не принял ({ex.Message})");
                    }
                    catch (PanelApiException ex)
                    {
                        Log($"заявка ID {item.PlayerId}: панель отказала ({ex.Message})");
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Остановка сервиса — единственный случай, когда цикл вправе выйти.
                return;
            }
            catch (Exception ex)
            {
                // Сюда попадает и таймаут панели: HttpClient бросает
                // OperationCanceledException, а раньше этот catch делал return —
                // цикл умирал молча, и заявки не приходили до перезапуска бота.
                Log($"опрос заявок: {ex.Message}");
            }

            Interlocked.Exchange(ref _approvalLoopTicksUtc, DateTime.UtcNow.Ticks);

            try
            {
                await Task.Delay(ApprovalPollInterval, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Цикл заявок под надзором: упал или залип — поднимаем заново.</summary>
    private void StartApprovalLoop(CancellationToken ct) =>
        _ = Task.Run(() => ApprovalSupervisorAsync(ct), ct);

    /// <summary>
    /// Сторож цикла заявок. Пишет в лог простой и перезапускает залипший цикл.
    /// </summary>
    /// <remarks>
    /// Однажды заявки перестали приходить после первой-второй штуки, и понять это
    /// из лога было нельзя: цикл выходил по <see cref="OperationCanceledException"/>
    /// от таймаута панели и молчал. Теперь любой такой случай — строка в логе и
    /// новый цикл, а не тишина до перезапуска сервиса.
    /// </remarks>
    private async Task ApprovalSupervisorAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var loopCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Interlocked.Exchange(ref _approvalLoopTicksUtc, DateTime.UtcNow.Ticks);
            var loop = Task.Run(() => ApprovalLoopAsync(loopCts.Token), loopCts.Token);

            while (!ct.IsCancellationRequested && !loop.IsCompleted)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), ct);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                var tick = new DateTime(
                    Interlocked.Read(ref _approvalLoopTicksUtc), DateTimeKind.Utc);
                var idle = DateTime.UtcNow - tick;
                if (idle < ApprovalStallWarn) continue;

                Log($"цикл заявок молчит {(int)idle.TotalSeconds} с — перезапускаю");
                loopCts.Cancel();
                break;
            }

            if (ct.IsCancellationRequested) return;

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static string BuildApprovalText(PendingApprovalInfo item)
    {
        var place = item.Place == "site" ? "сайт" : "игра";
        return
            "🔐 Новый вход с незнакомого IP\n\n" +
            $"Игрок: {item.Nick} (ID {item.PlayerId})\n" +
            $"IP: {item.Ip}\n" +
            $"Где: {place}\n" +
            $"Когда: {item.Created} UTC+7\n" +
            $"Заявка действует до: {item.Expires} UTC+7\n\n" +
            "Это ты? Подтверди вход — иначе сервер не пустит.";
    }

    private async Task HandleApprovalCallbackAsync(
        ChatTarget chat, int? messageId, bool approve, string token, CancellationToken ct)
    {
        if (token.Length < 16)
        {
            await EditOrSendAsync(
                chat, messageId, "Заявка повреждена — открой игру заново.",
                MenuKeyboard(), ct);
            return;
        }

        try
        {
            var result = approve
                ? await _panel.ApproveLoginAsync(token, chat.UserId, ct)
                : await _panel.DenyLoginAsync(token, chat.UserId, ct);

            var text = approve
                ? "✅ Вход подтверждён\n\n" +
                  $"{result.Nick} • {result.Ip}\n" +
                  "IP добавлен в доверенные. Вернись в игру и перезайди."
                : "❌ Вход отклонён\n\n" +
                  $"{result.Nick} • {result.Ip}\n" +
                  "Этот IP больше не пустят. Если это был не ты — проверь аккаунт.";

            await EditDecisionAsync(chat, messageId, text, ct);
        }
        catch (PanelApiException ex)
        {
            var text = ex.Code switch
            {
                "not_owner" => "Эта заявка принадлежит другому Telegram.",
                "not_found" or "already_decided" or "expired" =>
                    "Заявка уже закрыта или истекла.",
                "no_link" => "У аккаунта нет привязки Telegram.",
                _ => "Не получилось: " + ex.Message,
            };
            await EditDecisionAsync(chat, messageId, text, ct);
        }
        catch (Exception ex)
        {
            Log($"решение по заявке: {ex.Message}");
            await EditDecisionAsync(
                chat, messageId, "Сервер не ответил — попробуй нажать ещё раз.", ct);
        }
    }

    private async Task EditDecisionAsync(
        ChatTarget chat, int? messageId, string text, CancellationToken ct)
    {
        if (messageId is { } id)
        {
            try
            {
                await _bot.EditMessageText(
                    chat.ChatId, id, text,
                    replyMarkup: null,
                    cancellationToken: ct);
                return;
            }
            catch (ApiRequestException)
            {
                // Сообщение могли удалить — ниже отправим новое.
            }
        }

        await _bot.SendMessage(chat.ChatId, text, cancellationToken: ct);
    }
}
