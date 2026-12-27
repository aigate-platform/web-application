# Приёмочный smoke UI-20A

Дата: 27.12.2026 UTC. Снимки: main 5073879, design 7ca1c37. Запуск Chromium 158.0.8127.0 (временный совместимый headless), Playwright 1.62.0, Node v24.24.0, Vite 8.4.4, Vitest 4.1.12. Внешний сервер не использован; все запросы локального браузера обработаны штатным mock или контролируемым HTTP-stub. Записи состояния тестовой БД не создавались.

## Команды

Из корня проекта (Python зависимости: `frontend/docs/C-01_Web_UI/tools/requirements-fixtures.txt`, для UX-08 также python-docx, openpyxl, Pillow, pypdf):

```bash
python docs/qa/UI-20A/validate.py
python frontend/docs/C-01_Web_UI/tools/fixture_runner.py
python frontend/docs/C-01_Web_UI/tools/validate_common_contracts.py
python docs/qa/LK-15A/validate.py
python docs/qa/LK-14A/validate.py
python docs/qa/UX-08/validate.py
```

Из `frontend`:

```sh
npm ci
node scripts/validate-api-examples.mjs
npm run build
npm test
npx playwright install chromium
npm run test:e2e -- acceptance-smoke.pw.ts
npm run test:e2e
```

Если браузер уже доступен локально, `PLAYWRIGHT_CHROMIUM_EXECUTABLE` — путь к браузеру; не добавлять бинарник в Git. В Windows PowerShell использовать `npm.cmd` / `npx.cmd` при блокировке скриптов. Playwright запускает оба локальных сервера самостоятельно.

## Применимые результаты

| Команда / проверка | Факт | Код выхода |
|---|---|---:|
| `python docs/qa/UI-20A/validate.py` | 88/88 строк, 88 маршрутов, 57 обёрток; архив 86 + 2 | 0 |
| `node scripts/validate-api-examples.mjs` | 9 JSON-примеров | 0 |
| `fixture_runner.py` | 5 форм HTTP fixture | 0 |
| `validate_common_contracts.py` | 11 DTO, 3 профиля, 3 примера | 0 |
| LK-15A validator | 46 HTTP-примеров | 0 |
| LK-14A validator | 9 пользователей, 4 запроса, ссылки/роли/расходы/DTO | 0 |
| UX-08 validator | 12 оригиналов, ID, хеши, OCR-only PDF, DTO | 0 |
| `npm run build` | Сборка прошла; предупреждения chunk/import | 0 |
| `npm test` | 307/307, 28 файлов | 0 |
| `npm run typecheck` (после добавления smoke) | TypeScript проверен | 0 |
| `npm run test:e2e -- acceptance-smoke.pw.ts` | 4/4 первичный smoke ролей | 0 |
| Локальная точечная проверка production build | 3 текстовых assets, 0 совпадений по `demo_user`, `Demo-Access-2026`, `First-Access-2026-01`, `qa-stub-csrf`, `Synthetic-Only-2026`, `qa-session-user-A`, `Синтетический провайдер` | 0 |

Точечный поиск известных тестовых маркеров не является полноценным secret scan; реальный сетевой контроль запрещённых маршрутов, ACL и логов не подтверждён.

## Smoke-сценарии

Четыре новых браузерных проверки (`acceptance-smoke.pw.ts`): сотрудник (чаты, файлы, база знаний, скиллы, профиль); модератор (журнал ИБ, отсутствие административного меню); администратор (настройки, правила DLP, журнал чатов, база знаний); главный администратор (роль в профиле, выход). Полная локальная регрессия дополнительно включает UX-05 и UX-06. IT-34/37/50 выполняются в доступной части по [README.md](README.md), итоговый live статус BLOCKED до доступа к стенду.

## Полная локальная регрессия и ретест

`npm run test:e2e`: 23 теста, **22 PASS / 1 FAIL**, 3.0 минуты, код выхода 1. Все четыре новых smoke прошли. Сценарий IT-28 (выбор двух скиллов) остановился при первом клике по checkbox `QA скилл B`: состояние не изменилось. [Скриншот](evidence/IT28-checkbox.png) и [фрагмент ошибки](evidence/IT28-checkbox-error.txt). В этом прогоне не изменяли тест или приложение и не включали автоматические ретраи.

Повтор без изменений: `npm run test:e2e -- --project mock -g 'IT-28 personal skills CRUD' --repeat-each=2` — **2/2 PASS**, 35.5 секунды, код выхода 0. Не переименовываем первый прогон в 23/23; последний результат каждого сценария PASS, нестабильность остаётся открытой до проверки причины. В логе также снова воспроизвёлось предупреждение ResizeObserver; не скрывали. Запросы к реальному стенду не выполнялись.
