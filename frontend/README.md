# Orçaí Web

React + TypeScript + Vite + Material UI.

Consulte [o README principal](../README.md) para configurar o backend, executar a aplicação e testar.

- `npm run dev`: frontend na porta 5173, com proxy para a API na 5080.
- `npm run build`: compilação TypeScript e build de produção.
- `npm run lint`: análise estática.
- `npm run test:e2e`: jornadas de interface com fixtures de API.
- `$env:ORCAI_LIVE_URL = 'http://localhost:8080'; npm run test:e2e`: jornada real contra o Compose. Cria uma conta de teste com endereço único no domínio orcai.test.
