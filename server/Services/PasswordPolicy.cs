namespace SoftForTorg.Server.Services;

public static class PasswordPolicy
{
    public const int MinLength = 8;

    public static string? Validate(string? password, bool allowWeakDev = false)
    {
        if (string.IsNullOrWhiteSpace(password))
            return "Пароль обов'язковий";
        if (allowWeakDev)
            return null;
        if (password.Length < MinLength)
            return $"Пароль має містити щонайменше {MinLength} символів";
        if (password.Length > 128)
            return "Пароль занадто довгий";
        return null;
    }

    /// <summary>Well-known seed passwords that should be changed before production use.</summary>
    public static bool IsDefaultDemoPassword(string login, string password)
    {
        var l = login.Trim().ToLowerInvariant();
        return (l == "admin" && password == "admin")
               || (l == "cashier" && password == "cashier");
    }

    public static string Describe() =>
        $"Мінімум {MinLength} символів; для production-режиму демо-паролі admin/cashier блокуються після першого входу.";
}
