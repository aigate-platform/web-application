# Публичный API

[public-api.yaml](public-api.yaml) — общий контракт Frontend и Backend. [operations.json](operations.json) содержит реестр операций для генератора Frontend. [public-examples.json](public-examples.json) содержит синтетические примеры. Обновляйте затронутые файлы вместе с контрактом. Архивы в `docs/reference/` хранят исторические версии.

Для проверки JSON-примеров установите зависимости Frontend и запустите валидатор из `frontend/`.

```sh
node scripts/validate-api-examples.mjs
```

Для обновления TypeScript-типов и реестра маршрутов выполните `npm run api:generate` из `frontend/`. Генератор читает контракт и реестр из этого каталога.
