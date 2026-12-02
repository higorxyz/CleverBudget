# API Endpoints – CleverBudget

## Bases de URL
- Desenvolvimento: `http://localhost:5220/api/v2`
- Produção (Render): `https://cleverbudget-api.onrender.com/api/v2` (após ~15 min sem uso, a primeira requisição pode levar até 1 min)
- Versão padrão: `v2`. Ajuste o segmento após `/api/` para acessar versões anteriores, se disponíveis.

## Convenções
- Endpoints marcados com "Requer token" precisam do header `Authorization: Bearer <jwt>`.
- Respostas paginadas usam `PagedResult<T>` com campos `items`, `page`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`.
- Datas aceitam `yyyy-MM-dd` ou ISO-8601. Datas sem fuso são tratadas como UTC.
- Erros de validação, 429 (rate limit) e 500 usam `application/problem+json` (RFC 7807).
- Respostas de listagem/consulta enviam `ETag`; reenvie em `If-None-Match` para receber `304 Not Modified`.
- Enums relevantes:
  - `TransactionType`: `1=Income`, `2=Expense`
  - `RecurrenceFrequency`: `1=Daily`, `2=Weekly`, `3=Monthly`, `4=Yearly`

---

## Autenticação (`/api/v2/auth`)

### POST `/register`
- Cria usuário com nome e sobrenome.
- Corpo:
  ```json
  {
    "firstName": "Ana",
    "lastName": "Lima",
    "email": "ana@example.com",
    "password": "SenhaForte123!",
    "confirmPassword": "SenhaForte123!",
    "baseCurrency": "BRL"
  }
  ```
  `baseCurrency` é opcional (padrão `BRL`).
- Envia o e-mail de boas-vindas com o link de confirmação.
- 200 OK (`AuthResponseDto`):
  ```json
  {
    "token": "<jwt de acesso, 15 min>",
    "expiresAt": "2026-11-02T18:45:27Z",
    "refreshToken": "<token de sessão>",
    "refreshTokenExpiresAt": "2026-12-02T18:30:27Z",
    "email": "ana@example.com",
    "firstName": "Ana",
    "lastName": "Lima",
    "emailConfirmed": false
  }
  ```
- 400 Bad Request com `message` e `errorCode` (ex.: `EMAIL_ALREADY_EXISTS`, `PasswordTooShort`, `UNSUPPORTED_CURRENCY`).

### POST `/login`
- Requer `email` e `password`.
- Retorna o mesmo `AuthResponseDto` acima.
- 401 Unauthorized em credencial inválida (`errorCode: INVALID_CREDENTIALS`). A mensagem é a mesma para e-mail inexistente e senha errada.
- 401 com `errorCode: ACCOUNT_LOCKED` após 5 senhas erradas seguidas (bloqueio de 15 minutos).
- 429 Too Many Requests ao exceder 10 tentativas por IP em 15 minutos (vale para todo `/auth`); o header `Retry-After` indica quando tentar de novo.

### POST `/refresh`
- Corpo: `{"refreshToken": "..."}`. Troca por um novo par de tokens; **o refresh token antigo deixa de valer**.
- Use quando o token de acesso expirar (401). A sessão dura 30 dias e é renovada a cada uso.
- 401 `INVALID_REFRESH_TOKEN`: sessão expirada/revogada. 401 `REFRESH_TOKEN_REUSED`: um token antigo foi reapresentado; a sessão inteira é encerrada por segurança.

### POST `/logout`
- Corpo: `{"refreshToken": "..."}`. Encerra a sessão. 204.

### POST `/forgot-password`
- Corpo: `{"email": "..."}`. Se a conta existir, envia um link de redefinição válido por 2 horas. Sempre responde **202**.

### POST `/reset-password`
- Corpo: `{"email", "token", "newPassword", "confirmPassword"}`, com o `token` vindo do link.
- 204 em sucesso. Encerra **todas** as sessões abertas, desbloqueia a conta e marca o e-mail como confirmado.
- 400 `InvalidToken` se o link expirou ou já foi usado.

### POST `/confirm-email`
- Corpo: `{"userId", "token"}` (do link). 204 em sucesso.

### POST `/resend-confirmation`
- Requer token. Reenvia o e-mail de confirmação. 202.

> **Links dos e-mails:** com `Brevo__AppUrl` definido, apontam para o front-end (`{AppUrl}/confirm-email?userId=&token=` e `{AppUrl}/reset-password?email=&token=`), que deve chamar os endpoints acima. Sem ele, apontam para páginas simples servidas pela própria API em `/account/confirm-email` e `/account/reset-password`.
>
> Contas com e-mail **não confirmado** não recebem alertas de orçamento nem exportações por e-mail.

---

## Perfil (`/api/v2/profile`)

### GET `/`
- Requer token.
- 200 OK (`UserProfileDto`):
  ```json
  {
    "id": "8c6c...",
    "firstName": "Ana",
    "lastName": "Lima",
    "email": "ana@example.com",
    "photoUrl": "https://res.cloudinary.com/...",
    "emailConfirmed": true,
    "baseCurrency": "BRL",
    "createdAt": "2024-05-10T14:12:00Z"
  }
  ```

### PUT `/`
- Atualiza `firstName` e `lastName`.
- 200 OK: `{"message":"Perfil atualizado com sucesso"}`.

### PUT `/password`
- Corpo: `currentPassword`, `newPassword`, `confirmPassword`.
- 200 OK em sucesso (encerra as sessões abertas em outros dispositivos); 400 Bad Request retorna `message` e `errorCode` (ex.: `PasswordMismatch` para senha atual errada).

### PUT `/currency`
- Corpo: `{"currency": "USD"}`. Troca a moeda principal.
- Só é permitido enquanto a conta não tiver transações, recorrências, orçamentos ou metas (409 `BASE_CURRENCY_LOCKED`), porque os valores gravados não são reconvertidos.

### DELETE `/`
- Corpo: `{"password": "..."}`. **Exclui a conta e todos os dados** (direito de eliminação da LGPD). Irreversível. 204; 400 `INVALID_PASSWORD`.

### PUT `/photo` (legado)
- Define uma URL já hospedada. Deve ser evitado; permanece por compatibilidade.

### POST `/photo`
- Recebe `multipart/form-data` com campo `file` (até 5 MB, JPG/PNG/WebP).
- Exige credenciais Cloudinary configuradas.
- 200 OK: `{"message": "Foto enviada e atualizada com sucesso", "photoUrl": "..."}`.

---

## Orçamentos (`/api/v2/budgets`)

### GET `/`
- Query opcional: `year`, `month`, `scope`, `view`.
- `scope=current` retorna apenas os orçamentos do mês vigente.
- `view=summary` retorna um objeto com totais agregados (exemplo abaixo).
- `view=overview` retorna `BudgetOverviewDto` com totais consolidados, categorias em risco/conforto e recomendações para dashboards.
- Sem parâmetros especiais, 200 OK: lista de `BudgetResponseDto` com indicadores detalhados:
  - `historicalAverage`: média de gastos dos últimos 3 meses na categoria.
  - `projectedSpend`: projeção para o encerramento do mês considerando o ritmo atual.
  - `suggestedBudget`: sugestão de ajuste (expande quando há risco de estouro, reduz quando há folga consistente).
  - `budgetVariance` / `projectedVariance`: diferença vs histórico e vs orçamento planejado.
  - `dailyBudget`, `burnRate`, `burnRateVariance`: acompanhamento diário.
  - `transactionsCount`, `lastTransactionDate`, `recommendation` personalizada para ação rápida.

### GET `/paged`
- Query extra: `page`, `pageSize` (máx 100), `sortBy`, `sortOrder`.
- Retorna `PagedResult<BudgetResponseDto>`.

### GET `/{id}` | GET `/category/{categoryId}/period?month=&year=`
- Buscam orçamento específico ou por categoria/período.

#### Exemplo de resumo (`GET /?view=summary`)
```json
{
  "month": 11,
  "year": 2025,
  "totalBudget": 2500.00,
  "totalSpent": 1800.00,
  "remaining": 700.00,
  "percentageUsed": 72.0,
  "status": "Alerta"
}
```

#### Exemplo de visão consolidada (`GET /?view=overview`)
```json
{
  "month": 11,
  "year": 2025,
  "totalBudget": 3200.00,
  "totalSpent": 2150.00,
  "remaining": 1050.00,
  "percentageUsed": 67.19,
  "suggestedReallocation": 420.00,
  "recommendation": "Há 1 categorias em risco em novembro/2025. Priorize ajustes em Alimentação com excedente projetado de R$ 150,00.",
  "categories": [
    {
      "budgetId": 48,
      "categoryId": 5,
      "categoryName": "Alimentação",
      "amount": 1200.00,
      "spent": 950.00,
      "remaining": 250.00,
      "percentageUsed": 79.17,
      "status": "Crítico",
      "projectedSpend": 1350.00,
      "projectedVariance": 150.00,
      "suggestedBudget": 1417.50,
      "budgetVariance": 300.00,
      "potentialReallocation": 0.00,
      "dailyBudget": 40.00,
      "burnRate": 45.00,
      "burnRateVariance": 5.00,
      "transactionsCount": 12,
      "lastTransactionDate": "2025-11-17T18:32:14Z",
      "recommendation": "O ritmo atual indica estouro do orçamento. Reduza gastos discricionários ou aumente o limite para absorver despesas essenciais."
    },
    {
      "budgetId": 63,
      "categoryId": 8,
      "categoryName": "Transporte",
      "amount": 500.00,
      "spent": 180.00,
      "remaining": 320.00,
      "percentageUsed": 36.0,
      "status": "Normal",
      "projectedSpend": 360.00,
      "projectedVariance": -140.00,
      "suggestedBudget": 450.00,
      "budgetVariance": 50.00,
      "potentialReallocation": 140.00,
      "dailyBudget": 16.67,
      "burnRate": 12.00,
      "burnRateVariance": -4.67,
      "transactionsCount": 6,
      "lastTransactionDate": "2025-11-14T09:03:01Z",
      "recommendation": "Você está dentro do planejado. Continue acompanhando para manter o desempenho atual."
    }
  ],
  "atRisk": [
    {
      "categoryId": 5,
      "categoryName": "Alimentação",
      "status": "Crítico",
      "projectedVariance": 150.00,
      "remaining": 250.00,
      "potentialReallocation": 0.00
    }
  ],
  "comfortable": [
    {
      "categoryId": 8,
      "categoryName": "Transporte",
      "status": "Normal",
      "projectedVariance": -140.00,
      "remaining": 320.00,
      "potentialReallocation": 140.00
    }
  ]
}
```

### POST `/`
- Corpo:
  ```json
  {
    "categoryId": 12,
    "amount": 800.00,
    "month": 11,
    "year": 2025,
    "alertAt50Percent": true,
    "alertAt80Percent": true,
    "alertAt100Percent": false
  }
  ```
- 201 Created com `BudgetResponseDto`.
- 400 Bad Request quando já existe orçamento para a categoria no período ou categoria inválida.

### PUT `/{id}`
- Campos aceitos: `amount`, `alertAt50Percent`, `alertAt80Percent`, `alertAt100Percent`.

### DELETE `/{id}`
- Remove orçamento; 404 se não existir.

---

## Categorias (`/api/v2/categories`)

### GET `/`
- Query: `page`, `pageSize`, `sortBy` (name|createdAt|isDefault), `sortOrder`.
- Retorna `PagedResult<CategoryResponseDto>` com `isDefault`, `icon`, `color`.

### GET `/all`
- Lista completa (útil para combos).

### GET `/{id}` | POST `/` | PUT `/{id}` | DELETE `/{id}`
- Criação exige `name` e opcional `icon`, `color`.
- Atualização só funciona para categorias customizadas.
- DELETE falha com 400 quando categoria é padrão ou possui transações.

---

## Transações (`/api/v2/transactions`)

### GET `/`
- Query: `page`, `pageSize`, `sortBy` (`date|amount|description|category`), `sortOrder`, `type`, `categoryId`, `startDate`, `endDate`.
- Retorna `PagedResult<TransactionResponseDto>`:
  ```json
  {
    "items": [
      {
        "id": 42,
        "amount": 120.00,
        "type": 2,
        "description": "Supermercado",
        "categoryId": 5,
        "categoryName": "Alimentação",
        "categoryIcon": "utensils",
        "categoryColor": "#FF6B6B",
        "date": "2025-11-01T12:30:00Z",
        "createdAt": "2025-11-01T12:31:12Z"
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 87,
    "totalPages": 9
  }
  ```

### GET `/{id}`
- 404 quando a transação não pertence ao usuário.

### POST `/`
- Corpo mínimo:
  ```json
  {
    "amount": 120.00,
    "type": 2,
    "description": "Supermercado",
    "categoryId": 5,
    "date": "2025-11-01"
  }
  ```
- **Outra moeda:** inclua `"currency": "USD"`. O `amount` é o valor em dólar; a API converte para a moeda principal com a cotação do dia da transação. Para informar a cotação manualmente (ex.: a da fatura do cartão), envie também `"exchangeRate": 5.43`.
- 201 Created com `TransactionResponseDto`, que traz `amount` (moeda principal), `currency`, `originalAmount` e `exchangeRate`.
- 400 Bad Request se a categoria não for do usuário ou a moeda não for aceita; 503 se o provedor de cotações estiver fora do ar e nenhuma `exchangeRate` for informada.

### PUT `/{id}`
- Campos opcionais (`amount`, `type`, `description`, `categoryId`, `date`, `currency`, `exchangeRate`).
- Mudar valor sem mudar moeda nem data mantém a cotação original; mudar moeda ou data busca a cotação de novo.

### POST `/import`
- `multipart/form-data` com `File` (CSV) e opções `HasHeader`, `Delimiter`, `UpsertExisting`, `CategoryFallbackKind`.
- Colunas: `date,description,amount,type,category` e, opcionalmente, `currency`. Categorias inexistentes são criadas.

### DELETE `/{id}`
- 204 em sucesso, 404 se não existir.

---

## Transações recorrentes (`/api/v2/recurringtransactions`)

### GET `/`
- Query: `page`, `pageSize`, `sortBy` (`amount|description|frequency|startDate`), `sortOrder`, `isActive`.
- Retorna `PagedResult<RecurringTransactionResponseDto>` com campos `frequencyDescription`, `dayOfMonth`, `dayOfWeek`, `lastGeneratedDate`, `nextGenerationDate`.

### GET `/all`
- Lista sem paginação (aceita `isActive`).

### GET `/{id}` | POST `/` | PUT `/{id}` | DELETE `/{id}`
- Criação exige:
  ```json
  {
    "amount": 5000,
    "type": 1,
    "description": "Salário",
    "categoryId": 2,
    "frequency": 3,
    "startDate": "2025-11-01",
    "dayOfMonth": 1
  }
  ```
- Atualização permite ajustar `amount`, `description`, `endDate` e `isActive`.
- Para desativar/reativar use `PUT /api/v2/recurringtransactions/{id}` com `{"isActive": false}` ou `{"isActive": true}`.

---

## Metas (`/api/v2/goals`)

### GET `/`
- Query: `page`, `pageSize`, `sortBy` (`targetAmount|category|month|year`), `sortOrder`, `month`, `year`.
- Retorna `PagedResult<GoalResponseDto>`.

### GET `/all`
- Lista metas sem paginação (suporta `month`, `year`).

### GET `/{id}` | POST `/` | PUT `/{id}` | DELETE `/{id}`
- Criação requer `categoryId`, `targetAmount`, `month`, `year`.
- PUT aceita apenas `targetAmount`.

### GET `/status?month=&year=`
- Retorna `GoalStatusDto` com `currentAmount`, `percentage` e `status` (`Dentro`, `Em risco`, `Atingida`, etc.).

---

## Relatórios (`/api/v2/reports`)

### GET `/summary`
- Query: `startDate`, `endDate`.
- Exemplo:
  ```json
  {
    "totalIncome": 12000.00,
    "totalExpenses": 8200.00,
    "balance": 3800.00,
    "transactionCount": 94,
    "startDate": "2025-08-01T00:00:00Z",
    "endDate": "2025-10-31T23:59:59Z"
  }
  ```

### GET `/categories`
- Query: `startDate`, `endDate`, `expensesOnly` (default `true`).
- Retorna lista de `CategoryReportDto`.

### GET `/monthly?months=12`
- Retorna histórico dos últimos `n` meses (`MonthlyReportDto`).

### GET `/detailed`
- Junta `summary`, `topExpenseCategories`, `topIncomeCategories`, `monthlyHistory` em um `DetailedReportDto`.

---

## Insights Financeiros (`/api/v2/insights`)

### GET `/`
- Query: `startDate`, `endDate`, `categoryId`, `includeIncomeInsights`, `includeExpenseInsights`.
- Requer token. Constrói uma lista de `FinancialInsightDto` ordenados por severidade.
- Cada insight inclui `category`, `severity`, `title`, `summary`, `recommendation`, `impactAmount`, `benchmarkAmount`, `generatedAt` e `dataPoints`.
- Use `includeIncomeInsights=false` ou `includeExpenseInsights=false` para focar em um tipo de análise.

#### Exemplo de resposta
```json
[
  {
    "category": "SpendingPattern",
    "severity": "High",
    "title": "Gastos elevados em Restaurantes",
    "summary": "Os gastos atuais estão 60% acima da média dos últimos meses.",
    "recommendation": "Analise as transações excepcionais e limite novos gastos até equilibrar o orçamento.",
    "impactAmount": 180.0,
    "benchmarkAmount": 300.0,
    "generatedAt": "2025-11-07T12:34:56Z",
    "dataPoints": [
      {
        "label": "Mês atual",
        "value": 480.0,
        "benchmark": 300.0
      }
    ]
  }
]
```

### GET `/history`
- Query: `days` (1–365, padrão 30).
- Requer token. Retorna snapshots persistidos nos últimos `days`, úteis para dashboards e notificações.
- Usa o mesmo contrato `FinancialInsightDto` da rota principal.

---

## Previsão (`/api/v2/forecast`)

### GET `/?months=3`
- Requer token. `months` de 1 a 12, incluindo o mês atual.
- Para cada mês e categoria:
  - `committed`: ocorrências das transações recorrentes (datas exatas);
  - `variable`: estimativa dos lançamentos avulsos, pela média ponderada dos últimos 6 meses (os recentes pesam mais), descontando o que veio das recorrentes;
  - `actual`: só no mês atual, o que já foi lançado (a parte variável é proporcional aos dias restantes);
  - `budget` e `projectedOverBudget`: quando há orçamento para a categoria no mês.
- Totais por mês: `projectedIncome`, `projectedExpenses`, `projectedNet` e `cumulativeNet` (saldo acumulado).
- `confidence`: `Baixa` (0–1 mês de histórico), `Média` (2–3) ou `Alta` (4+).

---

## Conquistas (`/api/v2/achievements`)

### GET `/`
- Requer token. Retorna `level`, `levelName`, `points`, `nextLevelName`, `pointsToNextLevel`, `levelProgressPercentage` e a lista `achievements`, cada uma com `current`, `target`, `progressPercentage`, `unlocked` e `unlockedAt`.
- As conquistas são avaliadas a cada chamada. `newlyUnlocked` lista as que acabaram de ser desbloqueadas, para o app celebrar.
- Níveis: Iniciante (0), Organizado (50), Planejador (150), Estrategista (300), Mestre das Finanças (450 pontos).
- Uma conquista desbloqueada nunca é retirada, mesmo que os dados mudem.

---

## Moedas (`/api/v2/currencies`)

### GET `/`
- Requer token. Moedas aceitas (`code`, `name`, `symbol`). Fonte: Frankfurter; se o provedor estiver fora, usa uma lista padrão.

### GET `/rate?from=USD&to=BRL&date=2026-11-13`
- Requer token. Cotação de 1 `from` em `to` na data (padrão: hoje; datas futuras usam a mais recente). Útil para pré-visualizar a conversão.

---

## Administração (`/api/v2/admin`) — somente Admin

- `GET /overview`: usuários (total, confirmados, novos em 7/30 dias, ativos em 30 dias, bloqueados), volume de dados, **tamanho do banco vs. limite do plano** (`Admin__DatabaseSizeLimitMb`, padrão 512 MB) e informações do servidor.
- `GET /users?page=&pageSize=&search=`: contas com status e atividade (quantidade de transações, última atividade). **Nunca expõe valores financeiros.**
- `POST /users/{id}/unlock`: desbloqueia uma conta bloqueada por tentativas de login.
- `POST /users/{id}/revoke-sessions`: encerra todas as sessões da conta.
- `POST /users/{id}/resend-confirmation`: reenvia o e-mail de confirmação.

Contas comuns recebem 403.

---

## Exportação (`/api/v2/export`)

### Parâmetros de consulta comuns
Todos os endpoints de exportação suportam parâmetros opcionais via o objeto `export` para personalizar a formatação e entrega:

- `export.locale`: Cultura para formatação (ex.: "pt-BR", "en-US"). Padrão: "pt-BR"
- `export.variant`: "Summary" ou "Detailed". Padrão: "Detailed"
- `export.delivery`: `Download` (padrão) ou `Email`. Com `Email`, o arquivo vai como anexo para **o e-mail da conta autenticada**. Não é possível escolher outro destinatário, o que impede usar a API para enviar dados a terceiros.
- `export.currency`: Símbolo de moeda personalizado. Padrão: o símbolo da moeda principal da conta (os valores exportados estão nela). O CSV de transações inclui também `Moeda`, `ValorOriginal` e `Cotacao`.
- `export.cacheSeconds`: Duração do cache **privado** do navegador, em segundos. Padrão: 300. Proxies/CDNs nunca armazenam as exportações.

Com `Email`, a resposta é JSON com `mode` e `message`. Sem o Brevo configurado, retorna `422`.

### CSV
- `GET /transactions/csv?startDate=&endDate=&export.locale=pt-BR`
- `GET /categories/csv?export.variant=Summary`
- `GET /goals/csv?month=&year=&export.delivery=Email`
- Resposta para Download: arquivo `text/csv` gerado pelo CsvHelper com cabeçalhos em português.

#### Exemplo de resposta para entrega por Email
```json
{
  "mode": "Email",
  "message": "Arquivo enviado para o e-mail da sua conta."
}
```

### PDF
- `GET /transactions/pdf?startDate=&endDate=&export.locale=en-US&export.currency=USD`
- `GET /financial-report/pdf?startDate=&endDate=&export.variant=Summary`
- `GET /budgets/overview/pdf?year=&month=`
- `GET /goals-report/pdf?month=&year=&export.delivery=Email`
- Resposta para Download: `application/pdf` produzido pelo QuestPDF.

---

## Backups (`/api/v2/backups`)

- `GET /` — Lista backups disponíveis no diretório configurado. Retorna `fileName`, `sizeBytes` e `createdAt`.
- `POST /?download=false` — Gera novo backup. Se `download=true`, faz o download imediato do arquivo compactado (`application/gzip`). Caso contrário, grava no disco e responde com `fileName` e `storedOnDisk` (sem expor o caminho físico).
- `GET /{fileName}` — Download de um backup específico previamente gerado.
- `POST /restore` — Recebe `multipart/form-data` com o arquivo `.json.gz` e restaura todo o snapshot do banco, incluindo contas de usuário, papéis, classificação das categorias e histórico de insights. Snapshots da versão anterior (v2) continuam aceitos.

> **Somente administradores** (papel `Admin`, concedido às contas em `Admin__Emails`). Os backups contêm os dados de todos os usuários e a restauração substitui o banco inteiro. Usuários comuns recebem `403`.
>
> No Render Free o disco é apagado a cada deploy: prefira `POST /?download=true` ou o workflow de backup do GitHub Actions ([DEPLOYMENT.md](./DEPLOYMENT.md#backups)).

---

## Requisições autenticadas

Inclua sempre:
```
Authorization: Bearer <seu_jwt>
Content-Type: application/json
```

Exemplo PowerShell:
```powershell
Invoke-RestMethod -Method Get "https://localhost:7035/api/v2/transactions?page=1" -Headers @{ Authorization = "Bearer $token" }
```

---

## Referências úteis
- [AUTHENTICATION.md](./AUTHENTICATION.md)
- [ENVIRONMENT_VARIABLES.md](./ENVIRONMENT_VARIABLES.md)
- [ERROR_MESSAGES.md](./ERROR_MESSAGES.md)
- [DATABASE_SCHEMA.md](./DATABASE_SCHEMA.md)

---

## Health checks

- `GET /health/live`: processo no ar (não consulta o banco). Usado pelo Render.
- `GET /health/ready`: verifica a conexão com o PostgreSQL.
- Ambos sem autenticação e fora do rate limit. Respondem `{"status":"Healthy","checks":[...]}`.

## Versionamento

Todos os endpoints estão na **v2** (`/api/v2/...`). A versão também pode ser informada pelo header `x-api-version` ou pela query `api-version`; sem nenhuma delas, assume-se a v2.
