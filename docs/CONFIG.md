# Настройка: `config.json`

Файл лежит рядом с исполняемым файлом. При первом запуске сервер создаёт его сам,
с комментариями, и печатает путь. Сохранённый файл подхватывается **на лету** —
перезапуск нужен только для сетевых ключей (`server.lobbyPort`, `network.*`,
`tuning.packetPoolSize`, `disconnectTimeoutMs`, `netUpdateTimeMs`, `pingIntervalMs`);
сервер пишет в лог «нужен перезапуск».

Кривое значение не применяется молча: на каждую проблему одна строка в логе — какое
значение плохое и какое использовано вместо него. Если файл сохранён недописанным или
это невалидный JSON, работают прежние настройки, а не дефолты. `config` в консоли
печатает действующие настройки, `config reload` перечитывает файл.

```jsonc
{
  "launch": { "args": [], "dashboard": null, "title": null, "verbose": false },
  "server": { "welcomeMessage": "добро пожаловать", "maxMembers": 16, "lobbyPort": 7778 },
  "names":  { "enforce": true, "maxLength": 20, "kickDelaySec": 10 },
  "network": { "bindAddress": "0.0.0.0", "ignoreVpn": true },
  "publicAccess": { "address": null, "lobbyPort": 0, "matchPort": 0 },
  "lan": { "acceptedVersions": [], "acceptedVersionHashes": [] },
  "admin": {
    "ids": [ 1000000 ], "megaIds": [ 1000000 ],
    "adminOnlyCommands": [ "set", "end" ], "anyoneCanStart": true,
    "ban": { "enabled": true, "adminOnly": true, "file": "banlist.json",
             "minMinutes": 10, "maxDays": 90, "bindAliases": true, "byDevice": true,
             "notifyEveryone": true, "shadowRefreshSec": 60, "sweepSec": 5,
             "exposeIds": true }
  },
  "matchStart": { "mode": "auto", "auto": { "minPlayersPerTeam": 1 },
                  "ready": { "announceInChat": true, "resetOnLeave": true,
                             "allowUnready": true } },
  "timings": { "warmup": 3, "preStart": 3, "prep": 10, "roundTime": 109,
               "roundEndPause": 6, "bombFuse": 40, "totalRounds": 8,
               "winsNeeded": 0, "roundStartMoney": 800 },
  "tuning": { "tickMs": 33, "stateIntervalMs": 50, "reliableQueueSoftLimit": 256,
              "packetPoolSize": 4096, "disconnectTimeoutMs": 10000,
              "netUpdateTimeMs": 15, "pingIntervalMs": 1000, "healthIntervalSec": 10 },
  "debug": { "verbose": false, "captures": false, "capturesDir": null,
             "capturesMaxFiles": 4000, "capturesMaxBytesMb": 64, "matchChat": false,
             "health": true, "logPackets": false, "logDiscovery": false },
  "web": { "enabled": true, "bindAddress": "0.0.0.0", "port": 8080, "maxRooms": 64,
           "emptyRoomTtlSec": 180, "publicBaseUrl": "", "basePath": "",
           "secureCookies": false, "trustedProxies": [], "codeTtlSec": 1800,
           "limits": { "requestsPerSecond": 30, "refusalsBeforeBlock": 5,
                       "refusalWindowSec": 10, "blockDurationSec": 60,
                       "maxConnectionsPerIp": 8, "maxConnectionsTotal": 256 } },
  "test": { "noAdminPassword": false, "autoMegaAdmin": false, "noTelegramBinding": false }
}
```

## Секции

**`launch`** — то, что обычно пишут в командной строке. `args` дописываются к реальным
аргументам, консоль главнее. `--client` здесь **запрещён**: конфиг не переключает сервер
в режим пробы. `dashboard: null` — авто, `title` — название лобби.

**`server`** — `welcomeMessage` (первая строка новичку), `maxMembers` (для 2.1-снимка
всё равно показывается 5), `lobbyPort` (по умолчанию 7778, нужен перезапуск).

**`names`** — политика ников, одна на лобби и катку: клиент присылает ник дважды, и
модифицированный клиент может обойти лобби. Разрешены латиница, кириллица, цифры, пробел,
`_` и `-`; нужна хотя бы одна буква или цифра. Разметка (`<color=red>miro`), эмодзи,
пунктуация и невидимки отклоняются: игрока пускают в скрытое лобби, показывают причину и
кикают через `kickDelaySec`, если он не сменил ник. `enforce: false` выключает проверку.
Ники и текст чата очищаются от rich-text разметки, чтобы одно сообщение не перекрашивало
весь чат.

**`network`** — `bindAddress: "0.0.0.0"` слушает все интерфейсы сразу; конкретный адрес —
только его. `ignoreVpn: true` держит VPN/Hamachi/Radmin/ZeroTier в стороне, `false` —
слушает и на них.

**`publicAccess`** — доступ извне через playit.gg, туннели или проброс портов. Сервер
продолжает слушать свои порты, меняется только то, что он называет игрокам. `address` —
внешний IPv4; `lobbyPort` / `matchPort` — внешние UDP-порты, которые ведут на локальные
7778 / 7777 (сервер подставит их в `op9` и `JoinResponse`). `0` — не подменять. Пример:
playit даёт `209.25.141.16:6606` для лобби и `:6605` для матча →
`"address": "209.25.141.16", "lobbyPort": 6606, "matchPort": 6605`.
Старый `network.advertiseIp` миграция переносит сюда.

**`lan`** — какие версии клиента пускать. 2.07 встроена и принимается **всегда**, этот
блок её не выключает. `acceptedVersions` — строки версий, сервер сам считает MD5 так же,
как клиент. `acceptedVersionHashes` — готовые 32-символьные хеши, если строку версии не
знаешь. 2.1: `"acceptedVersionHashes": [ "CFB79534874676F3389BF74ABBE2E80E" ]`.
Всё остальное (2.06 и прочее) отклоняется.

**`admin`** — кто админ. Только по номеру аккаунта, никогда по нику: номер показан в игре,
в `/ids` и `/whoami` (`1000000`, `1000001`, …). `ids` — обычные админы, `megaIds` — мега
(они же админы); список правится только в конфиге и применяется на лету. `adminOnlyCommands`
по умолчанию `["set","end"]`: `/set` меняет параметры матча, `/end` завершает его.
`anyoneCanStart: true` — комнату может стартовать кто угодно, это и есть смысл автозапуска.
Права, роли и хеши паролей лежат в `auth/admins.json`. Подробности в
[`ADMIN.md`](ADMIN.md).

Если `admin.ids` пуст, админские команды не может выполнить **никто**: некому разрешать.
Свежий конфиг сразу содержит `1000000` в `ids` и `megaIds`, чтобы владелец не остался без
доступа; пароль лежит в `auth/1000000/password.txt`.

**`admin.ban`** — `minMinutes` (10) и `maxDays` (90, диапазон 1..365) — границы срока;
`byDevice` банит по стабильному ключу установки (смена ника и VPN не спасают);
`bindAliases` учит новые ключи только при жёстком совпадении (userId/IP/аккаунт, не ник);
`notifyEveryone` пишет всем в лобби «X забанен на 30м (причина)»; `exposeIds` показывает
в игре номер аккаунта вместо `Offline`; `sweepSec` и `shadowRefreshSec` — как часто
проверять срок и обновлять отсчёт в теневом лобби. `adminOnly: false` разрешит `/ban`
любому — не советую.

**`matchStart`** — как начинается катка:

| `mode` | Старт |
|---|---|
| **`auto`** (по умолчанию) | сервер сам, как только в каждой команде есть `auto.minPlayersPerTeam` игроков |
| `manual` | только вручную через `/set start` (нужны права на `/set`) |
| `ready` | все, кто **в катке**, нажимают `/ready`; сервер пишет «ник готов (1/3)» и стартует, когда готовы все |

`/ready` из лобби отклоняется — нужно быть в катке. Ушёл готовый — голос снимается и счётчик
пересчитывается, поэтому вышедший не может заблокировать старт. `/unready` отменяет голос
(отключается `ready.allowUnready`).

**`timings`** — фазы матча в секундах, применяются и через `/set`. `winsNeeded: 0` — взять
дефолт режима (Allies 8, Defuse 6); `winsNeeded: N` — жёстко N, режим не перебивает.

**`tuning`** — темп хоста. `tickMs` — период цикла, `stateIntervalMs` — рассылка поз,
`reliableQueueSoftLimit` — порог, после которого дропается только косметика (позы/RPC),
`healthIntervalSec` — как часто печатать `[health]` (0 — выключить).

**`debug`** — только для выделенного сервера; проба (`--client`) конфиг не читает вообще.
`captures` по умолчанию выключено: на 10+ игроках это тысячи файловых операций в секунду.
`logPackets` / `logDiscovery` включают шумный per-packet лог без общего `verbose`.

**`web`** — веб-панель. `maxRooms` — предохранитель (правило — одна комната на игрока),
`emptyRoomTtlSec` — пустая комната закрывается и номер освобождается, `codeTtlSec` — сколько
живёт код входа из лобби (30 минут), `trustedProxies` — IP/CIDR прокси, которым верим
`X-Forwarded-For`, `basePath` — подпуть за nginx, `secureCookies` — только за https.
Лимиты считаются на адрес, а не на человека. Подробности в
[`WEB_PANEL.md`](WEB_PANEL.md).

**`test`** — тестовые флаги, на боевом сервере держи `false`:
`noAdminPassword` пускает админа без пароля, `autoMegaAdmin` выдаёт мега-права первому
аккаунту, `noTelegramBinding` отключает обязательную привязку Telegram.
