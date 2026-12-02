# 🔧 Variáveis de Ambiente

Toda configuração pode vir de `appsettings*.json`, de variáveis de ambiente ou do arquivo `.env` (só em desenvolvimento). Em variáveis de ambiente, `__` (dois sublinhados) separa as seções: `JwtSettings__SecretKey` ↔ `JwtSettings:SecretKey`.

Modelo pronto: [`.env.example`](../.env.example).

## Obrigatórias em produção

| Variável | Descrição |
|----------|-----------|
| `DATABASE_URL` | Connection string do PostgreSQL. Aceita URL (`postgresql://user:senha@host/db?sslmode=require`) ou formato Npgsql (`Host=...;Database=...`). Tem prioridade sobre `ConnectionStrings__DefaultConnection`. Alternativa: `PGHOST`, `PGPORT`, `PGDATABASE`, `PGUSER`, `PGPASSWORD`. |
| `JwtSettings__SecretKey` | Chave HMAC dos tokens, **mínimo 32 caracteres**. Gerada automaticamente pelo `render.yaml`. Em desenvolvimento, se vazia, usa uma chave aleatória por execução. |

Sem qualquer uma delas, a API não inicia e informa o motivo no log.

## Segurança e acesso

| Variável | Padrão | Descrição |
|----------|--------|-----------|
| `Admin__Emails` | — | E-mails (separados por vírgula) que recebem o papel `Admin`. Só administradores acessam `/api/v2/backups`. O papel é concedido no startup e no login. |
| `Cors__AllowedOrigins` | — | Origens permitidas (separadas por vírgula). Vazio libera qualquer origem, o que é aceitável porque a API usa token Bearer, não cookies. |
| `JwtSettings__ExpirationMinutes` | `15` | Validade do token de acesso. |
| `JwtSettings__RefreshTokenDays` | `30` | Validade da sessão (refresh token), renovada a cada uso. |
| `Admin__DatabaseSizeLimitMb` | `512` | Limite de armazenamento exibido no painel admin (Neon Free). |
| `JwtSettings__Issuer` / `JwtSettings__Audience` | `CleverBudget` / `CleverBudgetUsers` | Emissor e público do token. |
| `RateLimiting__Enabled` | `true` | Liga/desliga o limite de requisições. |
| `RateLimiting__GlobalPermitPerMinute` | `100` | Requisições por minuto, por IP. |
| `RateLimiting__AuthPermitLimit` | `10` | Tentativas de login/registro por IP na janela abaixo. |
| `RateLimiting__AuthWindowMinutes` | `15` | Janela do limite de autenticação. |
| `ForwardedHeaders__ForwardLimit` | `1` | Quantos proxies confiar no `X-Forwarded-For`, para identificar o IP real atrás do proxy do Render. |
| `Swagger__Enabled` | `true` | Exibe a documentação Swagger na raiz. |

Independentemente do rate limit, cada conta é bloqueada por 15 minutos após 5 senhas erradas seguidas.

## Banco de dados

| Variável | Padrão | Descrição |
|----------|--------|-----------|
| `ConnectionStrings__DefaultConnection` | localhost (Development) | Usada quando `DATABASE_URL` não está definida. |
| `Database__MigrateOnStartup` | `true` | Aplica migrations pendentes ao iniciar. |

## E-mail (Brevo)

Sem `Brevo__ApiKey`, nenhum e-mail é enviado e a API continua funcionando normalmente.

| Variável | Padrão | Descrição |
|----------|--------|-----------|
| `Brevo__ApiKey` | — | Chave da API (<https://app.brevo.com/settings/keys/api>). |
| `Brevo__FromEmail` | `noreply@cleverbudget.com` | Remetente; precisa ser um remetente validado no Brevo. |
| `Brevo__FromName` | `CleverBudget` | Nome do remetente. |
| `Brevo__AppUrl` | — | URL do front-end. Os botões dos e-mails e os links de confirmação e redefinição de senha (`/confirm-email`, `/reset-password`) apontam para ela. Vazio: os links usam as páginas da própria API (`/account/...`) e os demais botões são ocultados. |
| `Brevo__SupportEmail` | — | E-mail de suporte no rodapé. Vazio oculta a linha. |

## Cotações (multi-moeda)

| Variável | Padrão | Descrição |
|----------|--------|-----------|
| `ExchangeRates__BaseUrl` | `https://api.frankfurter.dev/v2/` | Provedor de cotações (Frankfurter: gratuito, sem chave). As cotações consultadas ficam guardadas no banco. |

## Imagens (Cloudinary)

Sem as três credenciais, o upload de foto de perfil responde com erro amigável e o resto da API funciona.

| Variável | Descrição |
|----------|-----------|
| `Cloudinary__CloudName` | Nome da conta. |
| `Cloudinary__ApiKey` | Chave da API. |
| `Cloudinary__ApiSecret` | Segredo da API. |
| `Cloudinary__Moderation` | Opcional. Moderação automática (ex.: `aws_rek`). É um add-on com cota própria no Cloudinary; deixe vazio para não depender de recurso pago. |

## Backups em disco

O disco do Render Free é apagado a cada deploy. Mantenha desligado lá e use o workflow de backup (veja [DEPLOYMENT.md](./DEPLOYMENT.md#backups)).

| Variável | Padrão | Descrição |
|----------|--------|-----------|
| `BackupSettings__EnableAutomaticBackups` | `false` | Gera snapshots periódicos em disco. |
| `BackupSettings__RootPath` | `Backups` | Diretório dos snapshots. |
| `BackupSettings__RetentionDays` | `7` | Dias de retenção. |
| `BackupSettings__Interval` | `1.00:00:00` | Intervalo entre snapshots. |
| `BackupSettings__RunOnStartup` | `false` | Gera um snapshot ao iniciar. |

## Plataforma

| Variável | Descrição |
|----------|-----------|
| `PORT` | Porta HTTP (definida pelo Render). Padrão da imagem: `8080`. |
| `ASPNETCORE_ENVIRONMENT` | `Production` na imagem Docker; `Development` no `dotnet run` local. |
