namespace CleverBudget.Core.Interfaces;

/// <summary>
/// Monta os links enviados por e-mail. Com um front-end configurado (Brevo:AppUrl), aponta para ele;
/// senão, para as páginas simples servidas pela própria API em /account.
/// </summary>
public interface IAccountLinkBuilder
{
    string EmailConfirmation(string userId, string encodedToken);
    string PasswordReset(string email, string encodedToken);
}
