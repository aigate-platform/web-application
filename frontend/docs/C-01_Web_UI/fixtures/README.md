# Тестовые данные и заглушки

Только синтетические данные. Даты в JSON — фиксированный тестовый clock; не сравнивать с реальным временем. Непрозрачные ID в примерах не являются UUID для реального INSERT; для SQL seed используйте отдельное отображение на UUID. `synthetic_error_code` — пример безопасного кода, не расширение словаря ошибок. `semantic_negative` специально проходит JSON Schema, но должен быть отвергнут приложением.

[operations.json](../../../../docs/api/operations.json) — точный локальный реестр операций. `direction=provide` означает реализовать, `consume` — клиент/заглушка. Полные YAML в appendices не расширяют этот scope.

[http-cases.json](http-cases.json) — HTTP-фикстуры, 5 шт.

[behavior-cases.json](behavior-cases.json) — дополнительные бизнес-инварианты для тестов, не выполненные проверки.

```bash
python -m venv .venv
# Activate .venv for your OS, then:
python -m pip install -r tools/requirements-fixtures.txt
python tools/fixture_runner.py
```

Для потребляемого JSON API можно поднять одну детерминированную заглушку на loopback: `python tools/fixture_runner.py --serve CASE_ID --port 18080`. Подставьте ID из `http-cases.json`. Runner проверяет точное тело, обязательные headers и маршрут, возвращает выбранный fixture, считает вызовы. HTTP только для локального теста, без реальной авторизации; не включать в production Compose и не передавать секреты. Multipart проверяется отдельно native test client. Заглушка не симулирует stateful транзакции, TLS или полный API; для сценария с несколькими шагами используйте тестовый HTTP transport/несколько fake responses и state machine. Запуск валидатора не заменяет тестирование сервиса.

## Кейсы

| ID | Действие | Ожидается |
|---|---|---|
| double-send | Два click до ответа и reload в generating | Один POST; кнопка disabled; восстановление polling; CHAT_BUSY обработан |
| unsafe-preview | TXT/MD с <script> и HTML | Текст отображён буквально, никакого исполнения; запрос только к Backend |

Все исходные примеры в `appendices/` сохранены. Сгенерируйте недостающие fixtures по точным схемам и сценариям 09, не имитируя успех неизвестных операций. Для гонок нужны барьеры и реальные хранилища; для provider — mock со счётчиком и захватом только синтетического payload. Для отказов после отправки не симулировать повторную генерацию.

[test-index.json](test-index.json) — полный список локальных IT с пакетами, включая IT-40–50, которые описаны строками таблицы. Координатор сквозного теста не подменяет владельца конкретного сервиса.


[Общие DTO](../appendices/contracts/common-dto-cases.json) — положительные/отрицательные кейсы. [LLM-примеры](../appendices/contracts/llm-provider-examples.json) — два разных тестовых адреса одного протокола и local. Это данные для тестового транспорта, не реальные endpoints и не готовая production policy.
