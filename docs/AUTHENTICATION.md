# 🔐 Sistema de Autenticação - CleverBudget

O CleverBudget usa **ASP.NET Core Identity** para gerenciamento de usuários, combinado com **JWT** para autenticação stateless. Todas as rotas que precisam de login exigem um token emitido pelos endpoints de autenticação.

## Fluxo resumido

1. Usuário faz `POST /api/v2/auth/register` ou `POST /api/v2/auth/login`.
2. `AuthService` valida credenciais com o `UserManager<User>` do Identity.
3. Um `AuthResponseDto` é retornado com o token JWT, dados básicos do usuário e a data de expiração (`ExpiresAt`).
4. O front-end envia o token no header `Authorization: Bearer <token>` para acessar rotas protegidas.

> **Nota:** A versão v1 (`/api/auth/*`) permanece disponível para compatibilidade com integrações existentes.

## Endpoints principais (v2)

### Registrar usuário — `POST /api/v2/auth/register`

Request:
```json
{
  "firstName": "Maria",
  "lastName": "Silva",
  "email": "maria.silva@example.com",
  "password": "SenhaForte123",
  "confirmPassword": "SenhaForte123"
}
```

Response 200:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "email": "maria.silva@example.com",
  "firstName": "Maria",
  "lastName": "Silva",
  "expiresAt": "2024-11-04T15:30:45.123Z"
}
```

Erros mapeados pelo `AuthService`:
- `PASSWORD_MISMATCH` – nova senha e confirmação diferentes.
- `EMAIL_ALREADY_EXISTS` – e-mail já cadastrado.
- Códigos do Identity (`PasswordTooShort`, `PasswordRequiresUpper`, etc.) são convertidos para mensagens em português antes de retornar `400`.

### Login — `POST /api/v2/auth/login`

Request:
```json
{
  "email": "maria.silva@example.com",
  "password": "SenhaForte123"
}
```

Response 200: mesmo formato do registro (`AuthResponseDto`).

Erros:
- `401 Unauthorized` com `INVALID_CREDENTIALS` para e-mail inexistente ou senha incorreta. A mensagem é intencionalmente genérica para evitar enumeração de usuários.

### Alterar senha — `PUT /api/v2/profile/password`

Header obrigatório: `Authorization: Bearer <token>`

Request:
```json
{
  "currentPassword": "SenhaAtual123",
  "newPassword": "NovaSenha456",
  "confirmPassword": "NovaSenha456"
}
```

Respostas possíveis:
- `200 OK` – `{ "message": "Senha alterada com sucesso" }`
- `400 Bad Request` com:
  - `PASSWORD_MISMATCH` – confirmação não confere.
  - Códigos do Identity (`PasswordMismatch`, `PasswordTooShort`, etc.) convertidos para mensagens amigáveis.
- `404 Not Found` com `USER_NOT_FOUND` – usuário não existe (token inválido ou removido).

## Token JWT

- Algoritmo: `HS256`.
- Claims emitidas:
  - `nameid` (`ClaimTypes.NameIdentifier`): ID do usuário.
  - `email`: e-mail cadastrado.
  - `name`: nome completo.
  - `jti`: identificador único do token.
- A expiração padrão vem de `JwtSettings:ExpirationMinutes` (15 minutos). O valor é retornado em `ExpiresAt` no UTC; renove com o refresh token.

### Configuração

`appsettings.json` define o bloco `JwtSettings`:
```json
{
  "JwtSettings": {
    "SecretKey": "",
    "Issuer": "CleverBudget",
    "Audience": "CleverBudgetUsers",
    "ExpirationMinutes": 15,
    "RefreshTokenDays": 30
  }
}
```

- Os valores são lidos uma única vez em `JwtOptions` e usados tanto para **emitir** (`JwtTokenService`) quanto para **validar** os tokens. Não há como os dois lados divergirem.
- Em produção, a API **não inicia** sem `JwtSettings__SecretKey` com 32+ caracteres; o `render.yaml` gera uma chave aleatória. Em desenvolvimento e testes, se a chave estiver vazia, é gerada uma aleatória por execução.

### Validação na API

`Configuration/SecurityExtensions.cs` registra o JWT Bearer validando emissor, público, assinatura e expiração (tolerância de 1 minuto). Falha na validação gera `401`.

## Regras de senha (Identity)

Configuradas em `Configuration/SecurityExtensions.cs`:
- Tamanho mínimo: 8 caracteres.
- Obrigatório ter número, minúscula e maiúscula.
- Caractere especial **não** é exigido (`RequireNonAlphanumeric = false`).
- E-mails devem ser únicos (`RequireUniqueEmail = true`).

## Proteções

| Proteção | Regra |
|----------|-------|
| Bloqueio de conta | 5 senhas erradas seguidas bloqueiam a conta por 15 minutos (`errorCode: ACCOUNT_LOCKED`). |
| Rate limit de autenticação | 10 tentativas de login/registro por IP a cada 15 minutos (`429 Too Many Requests` com `Retry-After`). |
| Rate limit global | 100 requisições por minuto, por IP. `/health/*` não entra na conta. |
| IP real | `X-Forwarded-For` é respeitado (configurável em `ForwardedHeaders__ForwardLimit`) para que todos os clientes atrás do proxy do Render não dividam o mesmo limite. |

Todos os limites são configuráveis. Veja [ENVIRONMENT_VARIABLES.md](./ENVIRONMENT_VARIABLES.md#segurança-e-acesso).

## Sessões (refresh tokens)

- O login devolve dois tokens: o **token de acesso** (JWT, 15 minutos) e o **refresh token** (sessão de 30 dias).
- Quando o acesso expirar (401), chame `POST /api/v2/auth/refresh` com o refresh token. A API devolve um par novo, e o refresh token antigo deixa de valer (rotação).
- **Detecção de roubo:** se um refresh token já trocado for apresentado de novo, todos os tokens daquele login são revogados e é preciso entrar de novo.
- O banco guarda só o **hash SHA-256** do refresh token; um vazamento do banco não permite sequestrar sessões.
- Sessões são encerradas em `POST /auth/logout` (só a sessão atual), na troca ou redefinição de senha (todas) e pelo administrador (todas).

## Confirmação de e-mail e recuperação de senha

- O e-mail de boas-vindas traz o link de confirmação (válido por 3 dias); `POST /auth/resend-confirmation` reenvia.
- A confirmação **não bloqueia o login**, mas contas não confirmadas não recebem nada por e-mail (alertas, exportações). Isso impede cadastrar o e-mail de outra pessoa e mandar dados para ela.
- "Esqueci minha senha": `POST /auth/forgot-password` envia um link de uso único, válido por 2 horas, e sempre responde 202. `POST /auth/reset-password` define a nova senha, encerra todas as sessões e desbloqueia a conta.
- Os tokens dos links são gerados pelo ASP.NET Identity e protegidos pelo Data Protection, com chaves guardadas no banco.

## Papéis (roles)

- O papel `Admin` é criado automaticamente no startup.
- Contas cujo e-mail está em `Admin__Emails` recebem o papel no startup e a cada login. O token passa a incluir a claim `role`.
- **Endpoints restritos a Admin:** `/api/v2/backups/*`. Eles dão acesso ao banco inteiro (inclusive hashes de senha de todos os usuários) e à restauração completa. Usuários comuns recebem `403`.
- Depois de adicionar um e-mail a `Admin__Emails`, a pessoa precisa fazer login de novo para receber um token com o papel.

## Extras do fluxo

- Durante o registro, nove categorias padrão são criadas já classificadas (essencial, lazer, renda, investimento...).
- O e-mail de boas-vindas vai para uma fila em background, sem atrasar a resposta do cadastro. Só é enviado quando o Brevo está configurado.
- O `UserProfileService` expõe `GET /api/v2/profile` e `PUT /api/v2/profile` para atualizar nome e foto.

## Uso nos clientes

```bash
# obter token
curl -X POST http://localhost:5220/api/v2/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"maria.silva@example.com","password":"SenhaForte123"}'

# usar token
curl http://localhost:5220/api/v2/transactions \
  -H "Authorization: Bearer eyJhbGciOiJIUzI1NiIs..."
```

Em aplicações web/mobile, armazene o token com segurança (ex.: Secure Storage). Sempre envie no header `Authorization`.

## Boas práticas implementadas

- Token de acesso curto (15 minutos), sessão renovável com rotação e detecção de reuso, assinatura com chave de 32+ caracteres.
- Mensagens de erro genéricas no login: não revelam se o e-mail existe.
- Bloqueio de conta e rate limit por IP contra força bruta.
- Todas as consultas filtram pelo `UserId` recuperado do token.
- HTTPS recomendado/obrigatório em produção.

## Próximos passos desejáveis

1. MFA/2FA opcional (TOTP).
2. Login social (Google), mantendo a regra de tudo gratuito.

## Referências

- `CleverBudget.Api/Controllers/AuthController.cs`
- `CleverBudget.Infrastructure/Services/AuthService.cs`
- `CleverBudget.Api/Controllers/ProfileController.cs`
