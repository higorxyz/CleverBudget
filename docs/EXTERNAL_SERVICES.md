# 🔌 Serviços Externos

Todas as dependências externas têm plano gratuito, e todas as integrações são **opcionais**. Sem configuração, a funcionalidade é desligada e o resto da API continua funcionando.

| Serviço | Uso | Obrigatório | Custo |
|---------|-----|-------------|-------|
| [Neon](#neon-postgresql) | Banco PostgreSQL em produção | ✅ (ou outro PostgreSQL) | Free |
| [Render](#render-hospedagem) | Hospedagem da API | — | Free |
| [Brevo](#brevo-e-mail-transacional) | E-mails de boas-vindas, alertas e exportações | ❌ | Free (300/dia) |
| [Cloudinary](#cloudinary-fotos-de-perfil) | Upload de fotos de perfil | ❌ | Free |
| [Frankfurter](#frankfurter-cotações) | Cotações para transações em outras moedas | ❌ (só para moedas estrangeiras) | Free, sem chave |
| [QuestPDF](#questpdf-relatórios-pdf) | Relatórios PDF | biblioteca | Community (grátis) |
| CsvHelper | Exportação/importação CSV | biblioteca | MIT |
| Serilog | Logs estruturados no console (capturados pelo Render) | biblioteca | Apache-2.0 |

## Neon (PostgreSQL)

- Connection string em `DATABASE_URL`, no formato que o painel do Neon entrega (`postgresql://...?sslmode=require&channel_binding=require`). O `DatabaseConnectionResolver` converte para o formato do Npgsql, inclusive quando a URL não tem porta.
- Use a conexão **sem pooling** (host sem `-pooler`). Ela é compatível com as migrations do EF Core.
- O compute é suspenso quando ocioso e acorda sozinho na primeira consulta.
- Detalhes de deploy: [DEPLOYMENT.md](./DEPLOYMENT.md).

## Render (hospedagem)

- Imagem Docker definida em [`Dockerfile`](../Dockerfile) e serviço em [`render.yaml`](../render.yaml).
- O plano Free dorme após ~15 minutos sem tráfego. Veja em [DEPLOYMENT.md](./DEPLOYMENT.md#como-a-aplicação-lida-com-o-plano-gratuito) como a aplicação lida com isso.

## Brevo (e-mail transacional)

- **Integração:** chamada HTTP direta a `POST https://api.brevo.com/v3/smtp/email`, com `HttpClient` gerenciado pelo `IHttpClientFactory`. Não usa o SDK antigo (`sib_api_v3_sdk`), que estava obsoleto e guardava a chave num estado global.
- **E-mails enviados:**
  - boas-vindas com link de confirmação (fila em background, sem atrasar o cadastro);
  - confirmação de e-mail e redefinição de senha;
  - alertas de orçamento em 50%, 80% e 100% (`BudgetAlertService`);
  - exportações com `Delivery=Email`, sempre para o **e-mail da própria conta**.
- **Segurança:** todo dado vindo do usuário (nome, categoria) é escapado no HTML (`EmailTemplates`).
- **Variáveis:** `Brevo__ApiKey`, `Brevo__FromEmail` (remetente validado no Brevo), `Brevo__FromName`, `Brevo__AppUrl`, `Brevo__SupportEmail`.
- **Sem chave:** os métodos retornam `false` e registram um aviso. Nenhuma exceção é lançada.

## Cloudinary (fotos de perfil)

- **Endpoint:** `POST /api/v2/profile/photo`. Recorta em 500×500 com foco no rosto.
- **Validações antes do upload:** até 5 MB, formatos JPG/PNG/WEBP, conferência do tipo real pelos primeiros bytes do arquivo.
- **Moderação:** opcional, via `Cloudinary__Moderation` (ex.: `aws_rek`). É um add-on com cota própria, por isso vem desligada.
- **Sem credenciais:** o upload responde com erro amigável e as demais rotas de perfil funcionam normalmente. O cliente do SDK só é criado quando há credenciais.

## Frankfurter (cotações)

- **API:** `GET https://api.frankfurter.dev/v2/rate/{origem}/{destino}?date=AAAA-MM-DD`. Gratuita, sem chave, uso comercial permitido; o próprio projeto incentiva guardar as cotações.
- **Cache:** cada par e data consultado fica na tabela `CurrencyRates`, então a mesma cotação nunca é buscada duas vezes. A lista de moedas fica 24 h em memória.
- **Datas sem cotação:** datas futuras usam a de hoje; se o provedor não tiver dado para a data, usa a mais recente.
- **Provedor fora do ar:** lançamentos em moeda estrangeira respondem 503, a menos que o cliente informe `exchangeRate`. Recorrências em moeda estrangeira param naquela data e retomam na próxima execução, sem perder ocorrências. Lançamentos na moeda principal nunca dependem do provedor.
- **Atribuição (sugerida, não obrigatória):** "Cotações: Frankfurter (frankfurter.dev)".

## QuestPDF (relatórios PDF)

- Usado em `ExportService.Pdf.cs` (transações, relatório financeiro, orçamentos e metas).
- Licença Community, declarada em `Program.cs`. É gratuita para pessoas físicas e empresas com receita anual abaixo de US$ 1 milhão.

## Rate limiting

Usa o rate limiter **nativo** do ASP.NET Core (`Microsoft.AspNetCore.RateLimiting`), sem dependência externa. Ele limita por IP e identifica o IP real atrás do proxy pelo `X-Forwarded-For`. Os limites estão descritos em [AUTHENTICATION.md](./AUTHENTICATION.md#proteções).

## Referências no código

- `CleverBudget.Infrastructure/Services/EmailService.cs` e `Email/EmailTemplates.cs`
- `CleverBudget.Infrastructure/Services/CloudinaryImageUploadService.cs`
- `CleverBudget.Infrastructure/Services/ExportService*.cs`
- `CleverBudget.Infrastructure/Data/DatabaseConnectionResolver.cs`
- `CleverBudget.Api/Configuration/*`
