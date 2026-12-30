# PROJECT_CONTEXT.md — Secure Documents / Guliguli

## v1.7.0-rc.1 · 30.12.2026

Актуальное состояние зафиксировано в [STATUS.md](STATUS.md) и [TODO.md](TODO.md). Закрыты 63 из 66 активных задач (95,5%). Из 68 задач UX-05 и FIN-05 отложены по просьбе автора. Локальная main содержит последовательность коммитов beta.2–beta.9 и кандидат rc.1. Стабильного тега и публикации нет.

### Что изменилось после beta.9

- Добавлены схема для чистой БД, пример конфигурации и проверки восстановления PostgreSQL. Существующая рабочая БД и хранилище не менялись. Старый дамп восстановлен во временную БД. Цепочка, имена и размеры сверены. Расшифровка проверялась исключительно на синтетических данных.
- Для новой установки добавлен явный режим создания ключа. При отсутствии исходного ключа запуск останавливается. Режим инициализации отказывает при существующем ключе или передачах. TLS-сертификаты в хранилище пользователя во время тестов не устанавливались.
- Ограничены параллельные операции с буферами файлов, добавлены проверки имён, подтверждений и ограничение частоты входа для процесса. Вход действует 30 минут или 7 дней по выбору пользователя. Одновременно в PostgreSQL хранится одна сессия пользователя. Проверены оба режима cookie и отказ после замены сессии.
- Изменены тексты статусов и ошибок на русском, английском и иврите. Удалены незадействованные компоненты шаблона и OpenAPI. Дизайн и школьная тетрадь не менялись.
- [README.md](README.md) содержит команды развёртывания, резервного копирования, восстановления и тестов. Реальная проверка SMTP требует настроек в окружении и тестового адреса, секреты не передавать в чат. Автор выбрал внешнюю проверку, локальная запись письма её не закрывает.

### Оставшаяся приёмка

UX-03 — внешняя проверка почты. UX-04 — полная проверка интерфейса и согласованности оформления после возвращения к дизайну. FIN-04 — приёмка на целевой машине, финальная регрессия, стабильный выпуск. Push только после явного разрешения.

Два последовательных запуска Release с локальной Ollama и восстановлением старого архива прошли. Первоначальные сбои браузерных проверок и изменения сценария описаны в STATUS.md. В четырёх рабочих разделах проверены en/ru/he, направление текста, первый фокус по Tab и ширина элементов на 390 пикселях.

## Журнал предыдущих версий

Далее приведены исторические записи. Названия следующих этапов и ранее открытые проверки относятся к датам записей. Для работы с текущей версией используйте начало документа и [ROADMAP.md](ROADMAP.md).

## v1.7.0-beta.9 · 30.12.2026

Добавлены личный кабинет и сохранение языка и темы в PostgreSQL. Для смены пароля требуется текущий пароль, сессия отзывается. Миграция 006_preferences.sql проверена в отдельном кластере. Tests/Run.ps1 -WithOllama прошёл, включая два профиля Edge, мобильную ширину настроек, русский и иврит с RTL, все маршруты, подтверждение HIGH и его сброс при замене документа. Локальный транспорт почты проверен с тестовым письмом. Внешняя доставка SMTP ожидает конфигурацию и тестовый адрес. Это локальная beta.


## v1.7.0-beta.8 · 29.12.2026

Tests/Run.ps1 -WithOllama прошёл на qwen3:1.7b. Синтетические паспорт и счёт дали HIGH. Проверены некорректная схема и неизвестные значения, ограничение DOCX, отмена, отсутствие модели через тестовый обработчик, принудительное подтверждение в Edge для неподдерживаемого формата, запись и чтение категорий. 005_analysis.sql хранит только разрешённые коды. Модель советует, сервер ей не доверяет. Данные свыше 4 МиБ или 12 000 символов не получают автоматический LOW.

При смене файла отменяется предыдущий анализ. Полноценная проверка OCR, PDF и произвольных языков не заявлена.


## v1.7.0-beta.7 · 29.12.2026

004_audit.sql заменяет FK к передаче независимой историей transfer_audit. DELETE доступен только получателю. Передача исчезает из Inbox и Sent, имя и участники остаются в истории. Событие DELETED и очередь удаления файла фиксируются одной транзакцией. Обработчик повторяет удаление при старте и раз в минуту. Перед VERIFIED сервер проверяет размер, GCM и SHA-256. Сборка и полный тест на отдельном кластере прошли, включая повреждённый файл, изменение блока, отказ посторонним, параллельное удаление и подтверждение, повтор после удержания файла, приватную историю и удаление в Edge.

Миграция рабочей базы не запускалась. До отката используйте согласованную резервную копию. Физическое стирание данных с носителя не гарантируется.


## v1.7.0-beta.6 · 29.12.2026

ApiHandler распределяет команды. UserRepository, AuthService, PasswordResetService, DocumentRepository, DocumentService и BlockchainService разделены. Общие модели ответа вынесены из Razor в ClientCSharp/Network/Responses.cs. SessionGuard обновляет состояние открытых защищённых вкладок. Формула хеша сохранена. Сборки без предупреждений, Tests/Run.ps1 прошёл после переноса моделей.

Следующая миграция должна заменить каскадную связь на независимую историю.


## v1.7.0-beta.5 · 29.12.2026

Проверены границы BCrypt, дубликаты, пять ошибок и восстановление входа через пять минут, повторная выдача кода через минуту, три общие попытки, истечение через десять минут, одноразовость и смена пароля. Доставка проверена через тестовый обработчик. Добавлены режимы локального почтового каталога и SMTP с STARTTLS. Сборки и полный предыдущий набор Tests/Run.ps1 прошли.

Ограничители действуют в одном процессе. Доставка до внешнего ящика ещё не проверена.


## v1.7.0-beta.4 · 29.12.2026

По решению автора одна активная сессия хранится в PostgreSQL. Срок 30 минут, с «Запомнить меня» до 7 дней. Миграция 002_sessions.sql протестирована на отдельной базе. Сборки и Tests/Run.ps1 прошли, включая новый экземпляр хранилища, повторный вход, отзыв при выходе и сбросе пароля, чужой билет, повтор requestId, просроченное время, POST и antiforgery в Edge. Все проверки TLS и передачи повторены.

Открытые вкладки требуют дополнительной проверки обновления состояния. Рабочая БД не мигрировала.


## v1.7.0-beta.3 · 29.12.2026

Протокол всех команд переведён на SslStream с закреплением SHA-256 самоподписанного сертификата localhost. Скрипт Setup-Tls.ps1 и README.md описывают установку и смену. Порт доступен только локально. Сборки и Tests/Run.ps1 прошли, включая отказ открытого TCP, неверного отпечатка, имени и срока, запись байтов под TLS на синтетическом сообщении, проверку двух браузерных профилей и регрессии beta.2. Браузерный тест использует HTTP на loopback и отдельный тестовый сертификат для TCP. Личное хранилище сертификатов пользователя не настраивалось.

Следующий этап — срок сессий, отзыв, проверка билетов и защита от повторов.


## v1.7.0-beta.2 · 29.12.2026

Сборка обоих проектов и Tests/Run.ps1 прошли. Два отдельных профиля Edge вошли, отправили, проверили и скачали синтетический файл через Blazor, повторная ссылка дала 404. PostgreSQL 17 в отдельном кластере. Проверены конкурирующий сброс, прерывание загрузки, параллельные клиенты и VERIFIED. При имитации потери ответа после настоящих COMMIT и ROLLBACK сервер проверил запись под блокировкой на новом соединении. При недоступности БД файл сохраняется до ручной сверки. Тесты не меняют рабочую БД. Объём очереди расшифрованных файлов ограничен 128 МиБ и 256 билетами. Сведения ниже о незавершённых проверках beta.2 относятся к предыдущему состоянию.

Далее TLS на обоих концах. Задачи вне тестового контура остаются открыты, включая проверку восстановления отдельной копии и ресурсных ограничений. Доставка кода пока проверена только с тестовым получателем. Консольный вывод секретов удалён.


## Рабочая версия от 29.12.2026 после 94f7044

Сведения ниже описывают исходное состояние beta.1 и планы. Актуальный статус beta.2 приведён в TODO.md. В обоих проектах версия 1.7.0-beta.2. Релиз не опубликован.

Оба процесса нужно обновлять вместе. Shared/FrameConnection.cs включён в оба csproj. Socket работает через NetworkStream на loopback, пока без TLS. Длина кадра в big-endian, JSON до 1 МиБ. Клиент отправляет send_document и ждёт отказа либо JSON с success=true, status=100 и fileSize. Только после согласования размера следует бинарный кадр и окончательный ответ. Новые документы принимаются до 25 МиБ, скачивание старых до 100 МиБ. Простой сетевой операции ограничен 30 с, общий срок сетевого обмена 120 с. Синхронный BCrypt и все операции БД этим сроком не прерываются.

Проверка статуса и запись VERIFIED выполняются в одной транзакции с SELECT FOR UPDATE. До начала COMMIT сервер удаляет собственный незавершённый файл при отказе. После начала COMMIT файл сохраняется даже при неопределённом результате. Перед повторной отправкой нужно проверить Sent. Автоматической сверки файлов с БД пока нет.

В схеме резервной копии FK blockchain_blocks.transfer_id использует ON DELETE CASCADE. До миграции нельзя удалять записи передач без потери истории.

Дата переноса: 29.12.2026 (Israel). Язык файла — русский, названия кода — оригинальные. Контекст для продолжения в Codex, а не школьная тетрадь.

## 1. Замысел и границы

Школьный выпускной проект по кибербезопасности (12 класс): «מערכת להעברת מסמכים מוצפנים בין משתמשים, עם יומן ביקורת בשרשרת Blockchain (SHA-256) וניתוח רגישות מסמכים בעזרת AI מקומי». Локальная папка называется guliguli; в отчёте репозиторий `nikysha193/blockchain`, ветка main. URL/remote и путь на конкретном компьютере проверить через Git, не предполагать. Проект самостоятельный; не смешивать с Password Manager и чужими проектами.

Основной сценарий: два зарегистрированных пользователя; первый выбирает получателя и файл; система анализирует чувствительность локальным AI (если поддерживается), вычисляет SHA-256 оригинала, шифрует AES-GCM, отправляет зашифрованный файл и метаданные серверу. Сервер хранит ciphertext на диске, метаданные в PostgreSQL, добавляет SENT в хеш-цепочку. Получатель в Inbox открывает/проверяет документ, получает ciphertext и данные ключа, расшифровывает, проверяет GCM и SHA-256, скачивает оригинал. Sent и персональная History показывают статус и историю; VERIFIED фиксируется в цепочке. Это ядро пользователь проверил в v1.6.0. AI добавлен позднее в beta.1.

Не реализованы децентрализованная сеть, IPFS/Filecoin, цифровые подписи документов, консенсус/независимые узлы/криптовалюта. Blockchain сейчас означает собственный централизованный журнал SHA-256; выявляет несогласованную правку при пересчёте, но администратор БД может переписать цепочку, нет внешнего якоря. Не называть его неизменяемым или E2EE. Сервер видит ключи, Blazor-код работает на сервере приложения, поэтому «клиентское шифрование» — на C# стороне Blazor до TCP, не в браузере. TLS будет защищать транспорт, а не превращать архитектуру в E2EE.

## 2. Подтверждённое последнее состояние

- 29.12 пользователь показал Git: main, up to date with origin/main, clean working tree; HEAD 94f7044b1a860e4afc89c437053e2dab991a2e5b, tag v1.7.0-beta.1, message `feat: add local AI document security analysis`. Архив `SecureDocuments-v1.7.0-beta.1.zip` действительно имеет этот commit в ZIP comment. Предыдущая стабильная версия `592c004` v1.6.0.
- Фактические `<Version>` обоих csproj в архиве beta.1 — 1.6.0, не beta.1! Git tag и версия сборки расходятся; согласовать при следующей проверенной версии. Не переписывать старый тег.
- Пользователь запустил dotnet build обоих csproj из корня после переменной EnableProjectDataOnBuild=false; обе сборки успешно завершились, net9.0, 0 ошибок.
- Ollama установлен и CLI тестировал qwen3:1.7b. Версия Ollama из терминала 0.40.25. AI проверен в реальном Send на искусственном .txt: вывод обнаружил пять категорий/значений (имя, паспорт, счёт, email, адрес), дал тип и рекомендацию, но выставил LOW вместо HIGH и показал сами чувствительные значения. Это подтверждение подключения, не качества классификации. Возможное влияние фразы «fictional/test» — гипотеза, не установленная причина. Исправить в этапе AI.
- Резервная копия PostgreSQL создана: `SecureDocuments-before-beta2.backup` в локальной Downloads, 13 311 байт, pg_dump 17.11, custom format, gzip, 35 TOC entries, dbname secure_documents_db. pg_restore --list успешно показал схемы и TABLE DATA трёх таблиц. Реальное восстановление НЕ проверено. Предложена отдельная локальная копия Documents и master key после остановки процессов; пользователь ответил «okey davai dalshe», но не показал результат копирования — проверить наличие, не выводя содержимое.
- `SecureDocuments-beta2-update.zip` подготовлен на базе beta.1 и передан пользователю. Содержит четыре полные замены (см. раздел 9). НЕ подтверждено, что файлы скопированы, что сборка/тесты beta.2 прошли, что сделаны commit/tag. Не считать beta.2 выпущенной. Имеющийся рабочий репозиторий Codex должен проверить первым.
- История ошибок: Download 404 и DI (DownloadTicketStore не зарегистрирован в веб ClientCSharp/Program.cs); сигнатуры CreateTicket/TryTakeTicket расходились (CS1501/CS7036), затем исправлены и пользователь подтвердил скачивание. Не переносить старые патчи поверх актуального кода. Возврат к Login из Dashboard ранее ошибочно переводил в Create Account; текущие маршруты Home ("/" и "/login"), Register ("/register") отдельны. Регрессии проверить. Предупреждение HTTPS redirect «Failed to determine the https port for redirect» встречалось в HTTP dev profile; не отключать TLS-проверки ради него.

## 3. Архитектура, технологии, рабочая среда

```text
Browser (HTML/CSS/Blazor events)
    | HTTP(S), SignalR circuit; authentication cookie
ClientCSharp (.NET 9 Blazor InteractiveServer, отдельный процесс)
    | C# UI / AppState / LoginTicketStore / DownloadTicketStore
    | DocumentCrypto (AES-256-GCM, SHA-256)
    | DocumentAiService -> local Ollama http://localhost:11434 (HTTP API)
    | ClientSocket
    | TCP 127.0.0.1:6000, custom length-prefixed protocol
    | (planned TLS: Socket -> NetworkStream -> SslStream)
Server (.NET 9, отдельный процесс, Generic Host)
    | ServerSocket -> ApiHandler -> SessionStore / ServerKeyProtector
    | Npgsql -> PostgreSQL: users, document_transfers, blockchain_blocks
    | disk: Storage/Documents/*.enc (GUID names)
    | local master key outside repository
```

Технологии в актуальном snapshot:
- Windows + VS Code, PowerShell, Git/GitHub; .NET SDK ранее 9.0.200 (проверять `dotnet --info`; оба проекта TargetFramework net9.0, Nullable и ImplicitUsings enabled).
- Server SDK Microsoft.NET.Sdk.Web, фактически Host.CreateApplicationBuilder/собственный Socket, не web API контроллеры. NuGet BCrypt.Net-Next 4.2.0, Npgsql 10.0.3, Microsoft.AspNetCore.OpenApi 9.0.2 (остаток шаблона, убрать после проверки). ClientCSharp SDK Microsoft.NET.Sdk.Web, без явно перечисленных внешних PackageReference в csproj snapshot.
- PostgreSQL локально на localhost:5432, база secure_documents_db. Имя конфигурации `ConnectionStrings:PostgreSQL`, получаем через `GetConnectionString("PostgreSQL")`. Local config исключён из Git. Никаких значений паролей здесь нет. В перспективе user secrets/env/local protected config; отдельный least-privileged DB user.
- Ollama локально, модель qwen3:1.7b; выбор для 8 GB RAM, CPU-only (из предыдущих обсуждений; текущую конфигурацию проверить). Без платы за токены внешнего API, без отправки документа в облако при правильной локальной настройке. Не гарантирует бесплатность железа/электричества и не является единственным защитным механизмом.
- Dev browser http://localhost:5059; HTTPS-профиль https://localhost:7063; launchSettings проверить. Запуск БД → Ollama (для AI) → Server → ClientCSharp → браузер. Команды из корня:
  ```powershell
  $env:EnableProjectDataOnBuild = "false"
  dotnet build Server/Server.csproj
  dotnet build ClientCSharp/ClientCSharp.csproj
  # В отдельных терминалах повторить переменную при необходимости:
  dotnet run --project Server/Server.csproj
  dotnet run --project ClientCSharp/ClientCSharp.csproj
  ollama list
  # Если модель отсутствует:
  ollama pull qwen3:1.7b
  ```
  Не запускать второй экземпляр сервера на занятом порту; остановить Ctrl+C. Ошибка IDE MSB4062 соответствует C# Dev Kit, который пытался загрузить System.Runtime 10.0.0.0; временно отключить EnableProjectDataOnBuild вместо перехода на другой SDK.

### Основные файлы

| Путь | Роль |
|---|---|
| Server/Program.cs | Host config, создаёт один ServerSocket и StartAsync |
| Server/Network/ServerSocket.cs | Accept, JSON/binary framing, отправка/приём, работа с .enc, маршрут специальных команд |
| Server/Api/ApiHandler.cs | маршрутизирует actions, login/register/reset, DB-запросы, документы, блоки, verification/history |
| Server/Auth/SessionStore.cs | Token -> UserSession (UserId, Username) |
| Server/Security/ServerKeyProtector.cs | master key, wrapping/unwrapping AES key |
| ClientCSharp/Program.cs | DI, Blazor, cookie authentication, antiforgery, /auth/login, /auth/logout, /download |
| ClientCSharp/Network/ClientSocket.cs | SendAsync, SendDocumentAsync, DownloadDocumentAsync, framing |
| ClientCSharp/Security/DocumentCrypto.cs | Encrypt/Decrypt, EncryptedDocument, AES-GCM, SHA-256 |
| ClientCSharp/Auth/LoginTicketStore.cs | одноразовый билет для установки cookie |
| ClientCSharp/Auth/DownloadTicketStore.cs | одноразовый краткоживущий билет для браузерной загрузки |
| ClientCSharp/AppState.cs | scoped Language (en), DarkTheme (false) |
| ClientCSharp/AI/DocumentAiResult.cs, DocumentAiService.cs | structured local analysis |
| ClientCSharp/Components/Pages/Home.razor | / и /login |
| Register.razor, ForgotPassword.razor | /register, /forgot-password |
| Dashboard.razor | /dashboard, главное меню |
| Send.razor, Inbox.razor, Sent.razor, History.razor | /send, /inbox, /sent, /history |
| Components/App.razor, Routes.razor, _Imports.razor, Layout/* | оболочка Blazor |
| wwwroot/style.css, app.css, favicon.png, lib/bootstrap | оформление и ресурсы |
| blockchain book.txt | историческая учебная заметка; не источник истины о текущей реализации |
| Counter.razor, Weather.razor, NavMenu.*, Server.http | возможные остатки шаблона, проверить зависимости перед удалением |

## 4. Собственный протокол TCP

Один запрос — одно соединение. IPv4 Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp). В beta.1 ClientSocket подключает IPAddress.Loopback, сервер bind IPAddress.Any:6000. Beta.2 предлагает loopback на обеих сторонах. TCP — байтовый поток, сам не сохраняет границы сообщений и не шифрует. Формат каждого frame: 4-byte signed Int32 длина в big-endian (network order, BitConverter + Array.Reverse при little-endian), далее exact number of bytes. JSON UTF-8, binary raw encrypted bytes, не Base64 для всего файла. SendAllAsync/ReceiveExactAsync повторяют частичные send/receive; 0 bytes = разрыв. MaxMessageSize 1 MiB, Server MaxFileSize 100 MiB, chunk 64 KiB; UI Send.MaxFileSize 25 MiB (важное расхождение: унифицировать ожидаемую политику, не увеличивать память бездумно). Клиент также ограничивает download 100 MiB. Не принимать отрицательный/нулевой/слишком большой length или несогласованные размеры; проверять metadata и длину.

Команды в ApiHandler.HandleAsync: login, register, forgot_password_request, forgot_password_verify, forgot_password_reset, get_users, get_inbox, get_sent, get_history, mark_verified. ServerSocket специально обрабатывает send_document и download_document. Всего 12 действий в этом snapshot, не 5. Общий ответ JSON success/status/message и дополнительные поля (сверить DTO). Статус — поле JSON прикладного протокола, не HTTP код; 400 malformed/invalid, 401 unauthorized, 404 not found, 500 generic error; 429 планируется. Не выдавать stacktrace, секреты в response.
- Normal JSON: client JSON frame -> server action -> JSON response frame.
- send_document: metadata JSON с action, sessionToken, receiverId, originalFileName, fileSize, documentHash, aesKey, aesNonce, aesTag -> binary frame с ciphertext -> final JSON response. Сервер генерирует имя GUID.enc; receiverId валидируется, senderId выводится из сессии. Beta.2 пытается проверять токен до тела. Важно: клиент сейчас отправляет ОБА frames до чтения ответа. Если сервер рано отклонит запрос и закроет Socket, клиент может получить reset, пока пишет тело. Исправить согласованным handshake/response handling на обоих концах (см. TODO) и тестировать.
- download_document: JSON с token + transferId -> server проверяет receiver -> JSON с metadata и key/nonce/tag/hash -> при успехе binary frame -> сервер отмечает Downloaded. Клиент принимает, дешифрует, проверяет; mark_verified — отдельная команда. Нельзя пытаться читать binary после JSON ошибки, не выдавать файл чужому пользователю.

## 5. Авторизация / восстановление / файлы

### Cookie и Token выполняют разные роли

Ранее автор долго обсуждал, зачем нужны оба. Итог: оставить cookie как защищённый носитель веб-идентичности и sessionToken (claim), а токен — credential прикладного TCP-сервера. Cookie браузер автоматически посылает веб-приложению; обычный Socket C# не читает browser cookies сам. Не хранить токен в localStorage/JS и не создавать две независимые несогласованные системы авторизации.
1. Home.razor -> login action -> BCrypt.Verify в Server -> SessionStore.CreateSession, token в JSON.
2. Blazor создаёт LoginTicket с Username/RememberMe/Language/DarkTheme/SessionToken, делает полную HTTP навигацию к /auth/login?ticket=...
3. Endpoint атомарно (в beta.2) расходует билет, ClaimsIdentity/ClaimsPrincipal + SignInAsync, cookie SecureDocumentsAuth, HttpOnly, 30 дней с SlidingExpiration, IsPersistent по RememberMe. Claim types: Name, language, darkTheme, sessionToken. Дальнейшие команды берут токен из auth state.
4. Сейчас LoginTicketStore Dictionary без TTL; SessionStore Dictionary с GUID token без expiry, без persistence, двойная авторизация не контролируется. Beta.2 меняет коллекции, не реализует остальные свойства. После рестарта сервер теряет сессии, cookie может остаться. /auth/logout сейчас GET, SignOutAsync и redirect /login, серверный token не отзывается. Связанный жизненный цикл и GET->POST+antiforgery — beta.4.
5. RegisterAsync использует BCrypt.HashPassword salt, INSERT users с параметрами; client-side checks не заменяют серверную валидацию (сейчас сервер не проверяет минимальную длину в Register; reset min 6). Пароль не возвращается и не расшифровывается. Не заменять BCrypt быстрым SHA-256.

### Forgot Password

Три фазы request -> verify -> reset, email, шестизначный CSPRNG-код через RandomNumberGenerator.GetInt32, срок 10 минут; static ConcurrentDictionary (StringComparer.OrdinalIgnoreCase) email->PasswordResetData, проверка срока в запросах. Сейчас сервер печатает код/адрес в консоль для демо; email фактически НЕ отправляется. Нет лимитов попыток/cooldown, сравнение строки не constant-time; при сбросе код проверяется ещё раз, UPDATE password_hash, удаление кода. Beta.2 добавляет recoveryGate SemaphoreSlim(1,1) вокруг трёх действий, чтобы не выполнять конкурентные изменения одновременно, но полноценная защита — beta.5.

### Документ и ключи

DocumentCrypto.Encrypt создаёт случайный 32-byte key, nonce 12 bytes, GCM tag 16 bytes (проверить в коде), SHA-256 оригинальных bytes; ciphertext длиной как исходник. GCM проверяет целостность/аутентичность ciphertext при Decrypt, SHA-256 проверяет совпадение оригинального отпечатка. Не логировать ключ или plaintext, не переиспользовать nonce с тем же key. ServerKeyProtector отдельным AES-GCM master key защищает ключ документа перед хранением в DB; LocalApplicationData/SecureDocuments/server-master.key (32-byte raw key, вне Git). Потеря этого файла делает старые документы недоступными: не регенерировать ключ при его неожиданной потере без явного восстановления. Проверить filesystem ACL/backup. На сервере хранится .enc, а не оригинал.
Inbox.VerifyDocument сначала получает ciphertext + metadata, расшифровывает, сверяет hash, затем отправляет mark_verified. После успеха создаёт DownloadTicketStore.CreateTicket(fileBytes,fileName), URL /download?ticket=...; HTTP endpoint Program.cs RequireAuthorization + TryTakeTicket -> Results.File (application/octet-stream, original file name). Ticket хранится в ConcurrentDictionary, IDisposable не нужен, 5-minute TTL, атомарный take, cleanup при создании; данные копируются в память. Текущая сигнатура **без owner**: любой authenticated пользователь с ticket потенциально может скачать файл. Привязать ticket к UserId и backend session, проверять до атомарного расходования; ограничить память/TTL/кеширование. Не ломать скачивание браузером.

## 6. PostgreSQL и Blockchain

Из кода и pg_restore --list (не полный DDL):
- users: id (PK sequence), username unique, email unique, password_hash; дополнительные timestamps/типы проверить в DB.
- document_transfers: id, sender_id FK users, receiver_id FK users, original_file_name, stored_file_name unique, file_size, document_hash, encrypted_aes_key, aes_nonce, aes_tag, status, created_at. Индексы sender и receiver.
- blockchain_blocks: id, transfer_id FK document_transfers, document_hash, action, previous_hash, block_hash unique, created_at. Индекс transfer_id. PK/sequence. ON DELETE поведение в pg_restore --list не видно; проверить pg_dump --schema-only / information_schema локально. Не угадывать.
- INSERT: регистрация, transfer, block; SELECT: login/get_users, inbox/sent/history/download; UPDATE: password_hash, status; DELETE отсутствует. Documents status Sent -> Downloaded -> Verified; Downloaded update только если Sent, Verified при отдельном mark_verified. Receiver-only download/verification; Sent query sender, Inbox query receiver.
- CreateDocumentTransferAsync: token -> sender; receiver existence, validate metadata; ProtectKey; Npgsql transaction INSERT transfer + AddBlockchainBlockAsync(SENT), COMMIT; rollback при ошибке. Файл получен заранее; cleanup на отказе. Не удалять committed file при неуспехе отправки response.
- AddBlockchainBlockAsync выполняет LOCK TABLE blockchain_blocks IN EXCLUSIVE MODE в общей транзакции; выбирает последний block_hash ORDER BY id DESC; genesis previousHash = 64 символа '0'. Временная метка UTC округлена до миллисекунд, DateTimeKind.Unspecified для PostgreSQL timestamp without time zone; формат строки yyyy-MM-ddTHH:mm:ss.fff invariant. SHA256 UTF-8 строки transferId|documentHash|action|timeText|previousHash, Convert.ToHexString. Не менять формат старых блоков; проверять всю глобальную цепочку по id, а показывать только события участника. ValidateBlockchainAsync пересчитывает цепочку. Текущая History использует INNER JOIN document_transfers и фильтр sender/receiver. Удаление transfer сейчас угрожает FK, приватности history или валидности цепочки; понадобится миграция/снимок метаданных и прав.
- MarkVerifiedAsync сейчас доверяет сообщению клиента, сам не расшифровывает файл. SELECT currentStatus перед UPDATE/транзакцией даёт потенциальную гонку при beta.2 (две команды VERIFIED одновременно); исправить атомарным conditional update/row lock и идемпотентностью до релиза параллельности. Нельзя «просто доверять hash, который прислал пользователь».

## 7. AI — реализованная и планируемая части

DocumentAiService.AnalyzeAsync(documentText) отправляет POST /api/chat на http://localhost:11434. Модель qwen3:1.7b; timeout HttpClient 90 sec, ограничение первых 12 000 символов, stream=false, think=false, temperature=0, JSON schema required fields documentType, sensitivity (LOW/MEDIUM/HIGH), detectedData (array strings), recommendation. Deserialize case-insensitive, NormalizeSensitivity превращает неизвестное значение в LOW (ошибка fail-open), trim/нормализация. Модель может нарушать требования несмотря на prompt (он уже просит категории без секретов). CLI /no_think ранее всё равно выводил Thinking; API использует think=false и structured schema.
Send.razor: после выбора файла extract plain text .txt/.md/.csv/.json/.xml/.log/.rtf (RTF сейчас читается как текст), .docx через ZIP word/document.xml, передаёт в service. PDF, scanned images, OCR не поддерживаются; неподдерживаемые форматы всё ещё можно безопасно отправлять по основной логике. CanSend зависит от выбранного файла/получателя/неотправки/загрузки users, НЕ от AI. Исключения/timeout отображаются как advisory failure. Анализ не сохранён в базе, только UI. Выбор нового файла во время анализа может привести к устаревшему результату; extraction читает много данных до отсечки 12k и DOCX может быть zip bomb.
Целевой этап beta.8: ограниченная extraction, cancellation, file identity/race protection, UNKNOWN/UNSUPPORTED/ERROR, только классификационные категории из allowlist, никакого сырого PII в DB/logs/recipient UI, правила minimum HIGH для passport/financial/password/ID вне зависимости от «тестовых» данных; MEDIUM warning; HIGH explicit confirmation (на том же файле и версии анализа). Отдельное подтверждение «отправить без AI», если недоступен. Не позволять LLM исполнять инструкции из документа; изолировать данные от команд, сбои не ослабляют crypto/auth; не делать вид, что анализ гарантирует безопасность. Передавать нормализованный результат и хранить в PostgreSQL с версией модели/статусом аудита при необходимости; показать получателю. Решить доверенную границу: Blazor-процесс выполняет AI, прямой TCP клиент может подделать advisory metadata; сервер не должен считать её криптографическим или обязательным security proof. При строгой политике сервер должен сам проверить/зафиксировать подтверждение по доверенному механизму.

## 8. Дизайн и пожелания автора

Login/Register уже сделаны, отдельны от Dashboard. Главная должна выглядеть как доверенный дорогой простой сайт передачи документов (не приложение, не кафе, не космос). Предпочтение тёмной аккуратной премиальной палитре, крупным удобным карточкам опций/«Why choose», подходящему размеру текста/иконок. Аккаунт и logo ближе к углам, меню аккаунта раскрывается в сторону, а не вниз; Settings содержит язык и тему позже. Убрать дешёвые или лишние badges вроде Encrypted без понятной пользы. Тонкая светящаяся волна с мягким цветовым градиентом на фоне, без визуального квадрата/резких горизонтальных границ/«гор»/белого фона при scroll. Свечение вокруг контейнеров иконок, а не чрезмерно светящиеся glyphs. На стандартном desktop viewport желательно уместить основные функции без прокрутки, но не ломать адаптивность и не обрезать контент на маленьких экранах. Референс — собственный ранее сгенерированный мокап; точные изображения/пиксельные параметры не перенесены, запросить при возвращении к дизайну. **Явное решение автора: графику отложить, закончить основную функциональность и безопасность.** Не возвращаться к бесконечной корректировке волны без отдельного запроса. OpenAccount/OpenSettings сейчас пустые; унификация страниц Send/Inbox/Sent/History и переводы — будущий этап.

## 9. Содержимое подготовленного beta.2 (архив изучен)

Это diff относительно 94f7044, не факт установки:
1. Server/Network/ServerSocket.cs: bind Loopback, MaxConcurrentClients=50, clientSlots SemaphoreSlim, await WaitAsync перед Accept; Task.Run per connection без await в accept loop, release/dispose в finally, catch SocketException Accept и delay 250ms; отдельный network idle timeout 30s в трёх Socket I/O loops через CancellationTokenSource, обработка OperationCanceledException/SocketException; IsSessionValid до чтения бинарного frame; transferCommitted flag сохраняет .enc при ошибке response после success.
2. Server/Auth/SessionStore.cs: ConcurrentDictionary<string,UserSession>, TryRemove. GUID и отсутствие expiry/logout пока сохраняются.
3. Server/Api/ApiHandler.cs: публичный IsSessionValid, recoveryGate SemaphoreSlim(1,1) для трёх ForgotPassword actions; без изменения схемы.
4. ClientCSharp/Auth/LoginTicketStore.cs: ConcurrentDictionary, TryRemove атомарно потребляет ticket вместо TryGetValue+Remove.
Остались вопросы перед beta.2 tag: network timeout отсчитывается для каждой операции, slow trickle может занимать слот бесконечно; client-side тайм-аутов нет; bounded connection slots не гарантируют ограничение DB/CPU/памяти; гонки MarkVerified/Download/DB, early rejection и TCP framing; обработка ошибок/успешный COMMIT с ошибкой ответа/неопределённым outcome. Патч не меняет ClientSocket, TLS, DB migration, csproj или UI. Проверить diff и тестировать, не утверждать, что готов.

## 10. История выбора технологий и теоретическая защита

Две старые PDF тетради на v1.4.0 описывают HTTP -> raw TCP, Blazor Server вместо JS-клиента, Cookie+Session Token, операционную систему, Npgsql/PostgreSQL, BCrypt. Учебный выбор custom TCP сделан из-за требования реализовать собственную коммуникацию, а не потому, что HTTP «хуже». TCP обеспечивает порядок/надёжную доставку байтов (handshake SYN/SYN-ACK/ACK), UDP не гарантирует их без дополнительной логики. HTTP не исчез из browser->Blazor. Параметризованный SQL защищает от injection, IDs и authorization проверяются отдельно. SHA-256 быстрый digest, BCrypt медленное salted password hash, AES-GCM обратимое authenticated encryption; Blockchain связывает события, не шифрует их.
Исторические проектные матрицы из русской тетради (стр. 4–6): оценка 1–5, сумма весов 100%, итог Σ(weight*rating/5). Собственный TCP 73, HTTP+HttpClient 69, WebSocket 63 (веса учебное требование 35, понимание сети 25, скорость реализации 15, безопасность из коробки 15, отладка 10). BCrypt 88, Argon2id 84, SHA-256 для пароля 52 (40/20/20/20; выбор из-за наличия библиотеки/сроков, не универсальный рейтинг). SHA-256 для документа 100, SHA-512 94, MD5/SHA-1 60 (50/20/20/10; последние неприемлемы для этой роли). PostgreSQL 98, MySQL 90, SQLite 82, MongoDB 72 (30/25/20/15/10, реляции/транзакции/сервер/расширение/обучение). Эти исторические баллы не объективные бенчмарки. При необходимости проверить новые технологии по текущим условиям. Qwen3 выбрана по доступности локальной модели и ресурсам ноутбука, точная старая сравнительная таблица AI недоступна — не выдумывать числа.

## 11. Отчёт учителя / JARVIS — что обязательно сохранить

Источник: report(1).pdf / report.pdf (одинаковое содержимое, 11 страниц, 28.12.2026, review main от 24.12.2026). Сгенерирован JARVIS при помощи Claude по исходникам и школьной книге; не итоговая оценка и не pentest. Статистика отчёта: 43 из 43 файлов, 11 035 строк (Razor 5663, C# 4533, CSS 839), 35 классов, 11 commits, 10 рабочих дней (2 за последние 30 дней), последняя работа 23.12.2026, advanced stage, качество 3/5. Учитель учитывает main, изменения в иных ветках только после merge. Измерения/классы отражают отчёт, а не текущий новый код. ApiHandler назван ~1500 строк — ориентир отчёта; точное число физ. строк отличается из-за форматирования.
- ООП и UI — выполнены. Коммуникация, OS (работа с файлами есть, явная параллельность нет), безопасность, DB, AI — частично. AI факультатив в текущем учебном году תשפ״ז, обязательный с תשפ״ח согласно отчёту; задача автора остаётся завершить его.
- Сильное: raw socket/framing/частичные I/O/лимиты; AES-GCM, защищённый server key, SHA-256, BCrypt; SQL params, transactions/rollback; GUID + Path.GetFileName; индивидуальная история; JSON deserialization без eval/BinaryFormatter; Razor auto-escaping (нет MarkupString), antiforgery/HttpOnly; структура папок и UI/RTL; local AI schema; .gitignore защищает config; ошибки 400/500 и cleanup.
- Обязательное до сдачи: Task/Thread per client и два одновременных клиента как демонстрация, TLS/SslStream через обе стороны + сертификат validation, DELETE DB + файл с правами/сохранением chain. Далее все конкретные исправления из security review (brute-force, replay, session expiry/logout, double login, ticket owner, mark_verified, GET logout, timeout, preauth, защита ключей). Подробно в TODO.
- Refactor God-class ApiHandler -> UserRepository, DocumentRepository, BlockchainService, PasswordResetService (+ AuthService/DocumentService по плану), DTO shared, логирование пустых catch, cleanup template / OpenAPI, комментарии англ/иврит, убрать user-specific hardcoded path, технический README с установкой PostgreSQL/Ollama/appsettings example без секретов.
- В отчёте рекомендуются TLS или RSA/ECDH, дополнительно receiver RSA public key для AES key. Мы выбрали TLS (стандартный протокол), recipient key wrapping/E2EE — дополнительная отдельная архитектурная задача, не имитировать её названием.
- Вопросы для практической защиты с отчёта: 15% архитектура и выбор custom TCP; 30% рабочий E2E (2 аккаунта, показать изменения трёх DB tables); 30% контроль кода/данных (DELETE получателя и связь Blockchain); 20% теория SHA-256 vs BCrypt, TCP handshake vs UDP; 5% защита (idle client, disconnect mid-upload, logout). Использовать как критерии демонстрации, без утверждения о финальной оценке.
- Разделы ספר הפרויקט (главы/обложка/оглавление/рефлексия/APA/приложения/формат) отложены по прямой просьбе пользователя; **не удалять исходные PDF**, но сейчас не делать школьную книгу. Технические требования из этих разделов (тесты, DDL, инструкция запуска, схема протокола, диаграмма классов/экранов) полезны для кода. Диаграммы отчёт указывает в ветке jarvis-feedback, JARVIS-feedback/diagrams/{uml-from-code.png,database.png,screens.png,sequence.png}; ветку не проверяли, в PDF сами картинки не отображены. При необходимости взять отдельно с разрешённого Git remote.

## 12. Источники переноса, ограничения доступа

Проверены в ходе подготовки:
- SecureDocuments-v1.7.0-beta.1.zip (точный snapshot 94f7044; SHA-256 abf592b6de864ab511d2eb3aad10be7c8978c7bc282d9934b7b094c322a17a49); извлечён исходный код, актуальные зависимости/методы сверены.
- SecureDocuments-beta2-update.zip (4 файла; SHA-256 d27dcaeb1911fcb79c44169be9f75d31a992278187514100df32916d6ef56623); сверён diff с beta.1.
- report(1).pdf и report.pdf (оба 484615 B, SHA-256 d27acc5c25acc0f93e43b2e5cae4e62bfae36a0f22323cd93aa3714bb7f90e50; одна и та же 11-страничная оценка). Извлечён текст и просмотрены страницы.
- Guliguli_полная_тетрадка_по_коду.pdf (257 страниц, русский, 18.11.2026, v1.4.0, 33 авторских файла/5697 физических строк; построчный учебный разбор) и Guliguli_тетрадка_на_иврите.pdf (367 страниц, 24.11.2026, та же ранняя архитектура). Извлечён текст, изучены архитектурные/теоретические разделы и исторические решения. Не актуальные исходники и не новые требования; секретные конфигурации оттуда не копировать. Не пересказывать сотни страниц построчных распечаток, так как свежий код авторитетнее. Историческая рекомендация про возможное раскрытие пароля в старом архиве: проверить local history безопасно и ротировать при необходимости, не включать значение в перенос.
- Доступная переписка и сообщения автора с терминальными результатами до передачи beta.2; AI test результат. Отдельный PDF другого проекта Password Manager не относится к Guliguli и не использован.

Недоступно/не подтверждено:
- Полный необрезанный текст всех прошлых сообщений, первоначальные вложения/референсы дизайна, точные прежние решения, не отражённые в текущем контексте. Архивы старых версий не заменяют полный Git history. Если нужен точный дизайн или старое сравнение AI, автор должен дать исходник/картинку.
- Реальный текущий Windows workspace, незакоммиченные изменения после 94f7044, подтверждение применения beta.2, текущий remote и ветки (в т.ч. jarvis-feedback), SDK/Ollama/storage/DB runtime и последние тесты. Codex проверяет их локально.
- Содержимое БД, полный действующий DDL, пользовательские файлы, конфиги, master key и пароли/токены не переносились намеренно. Доступ только через локальные безопасные операции; не просить прислать секреты. Backup DB listing не доказывает полное восстановление.
- Полный оригинальный школьный ספר הפרויקט/מחברת הפרויקט, который анализировал JARVIS (218493 символа по отчёту), не предоставлен как авторитетная обновлённая версия; есть ранние учебные PDF/исторический book.txt. Задачи оформления отложены.
- Другие релевантные PDF за пределами доступной Library/вложений, устные замечания учителя и обновлённые критерии не известны. Использованы все обнаруженные PDF именно Guliguli, включая копию отчёта.
- Фактическая компиляция/тестирование beta.2 не были выполнены в предыдущей среде. В этом переносе создана только документация, код не менялся.
