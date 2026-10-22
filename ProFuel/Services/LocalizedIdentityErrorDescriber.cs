using Microsoft.AspNetCore.Identity;

namespace ProFuel.Services
{
    public class LocalizedIdentityErrorDescriber : IdentityErrorDescriber
    {
        private static IdentityError E(string code, string english, string arabic) =>
            new IdentityError { Code = code, Description = Lang.IsArabic ? arabic : english };

        public override IdentityError DuplicateEmail(string email) =>
            E(nameof(DuplicateEmail), $"Email '{email}' is already taken.", $"البريد الإلكتروني '{email}' مستخدم بالفعل.");

        public override IdentityError DuplicateUserName(string userName) =>
            E(nameof(DuplicateUserName), $"Email '{userName}' is already taken.", $"البريد الإلكتروني '{userName}' مستخدم بالفعل.");

        public override IdentityError InvalidEmail(string? email) =>
            E(nameof(InvalidEmail), $"Email '{email}' is invalid.", $"البريد الإلكتروني '{email}' غير صالح.");

        public override IdentityError InvalidUserName(string? userName) =>
            E(nameof(InvalidUserName), $"Email '{userName}' is invalid.", $"البريد الإلكتروني '{userName}' غير صالح.");

        public override IdentityError PasswordTooShort(int length) =>
            E(nameof(PasswordTooShort), $"Passwords must be at least {length} characters.", $"يجب ألا تقل كلمة المرور عن {length} أحرف.");

        public override IdentityError PasswordRequiresDigit() =>
            E(nameof(PasswordRequiresDigit), "Passwords must have at least one digit ('0'-'9').", "يجب أن تحتوي كلمة المرور على رقم واحد على الأقل.");

        public override IdentityError PasswordRequiresLower() =>
            E(nameof(PasswordRequiresLower), "Passwords must have at least one lowercase letter ('a'-'z').", "يجب أن تحتوي كلمة المرور على حرف صغير واحد على الأقل (a-z).");

        public override IdentityError PasswordRequiresUpper() =>
            E(nameof(PasswordRequiresUpper), "Passwords must have at least one uppercase letter ('A'-'Z').", "يجب أن تحتوي كلمة المرور على حرف كبير واحد على الأقل (A-Z).");

        public override IdentityError PasswordRequiresNonAlphanumeric() =>
            E(nameof(PasswordRequiresNonAlphanumeric), "Passwords must have at least one non alphanumeric character.", "يجب أن تحتوي كلمة المرور على رمز خاص واحد على الأقل.");

        public override IdentityError PasswordMismatch() =>
            E(nameof(PasswordMismatch), "Incorrect password.", "كلمة المرور غير صحيحة.");

        public override IdentityError InvalidToken() =>
            E(nameof(InvalidToken), "Invalid token.", "الرمز غير صالح أو منتهي الصلاحية.");
    }
}