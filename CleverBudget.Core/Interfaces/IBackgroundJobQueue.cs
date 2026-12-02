namespace CleverBudget.Core.Interfaces;

/// <summary>
/// Fila em memória para tarefas curtas fora do ciclo da requisição (ex.: e-mail de boas-vindas).
/// Cada tarefa roda em um escopo de DI próprio, então pode usar serviços scoped com segurança.
/// </summary>
public interface IBackgroundJobQueue
{
    void Enqueue(string description, Func<IServiceProvider, CancellationToken, Task> job);
}
