using Forma.Web.Models;

namespace Forma.Web.Application;

/// Нормализация имён существующих аккаунтов.
/// Живёт в Application, потому что это содержимое каталога и учётных записей,
/// а не инфраструктура хранения; JsonStore лишь вызывает применение.
public static class InitialAliases
{
    public static void Apply(StoreState state)
    {
        foreach (var user in state.Users)
        {
            if (user.Id == "initial-customer" && user.Name == "Александра") user.Name = "Покупатель";
            if (user.Id == "initial-moderator" && user.Name == "Мария Волкова") user.Name = "Модератор";
        }
    }
}
