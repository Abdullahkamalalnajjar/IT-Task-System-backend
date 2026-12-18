using System.Net;

namespace ItTaskSystem.Infrastructure.Identity;

/// <summary>Bilingual (English + Arabic) HTML bodies for account emails.</summary>
public static class EmailTemplates
{
    private const string SystemName = "IT Task System";

    public static (string Subject, string Body) Credentials(string fullName, string userName, string temporaryPassword, string loginUrl, int validHours)
    {
        var name = E(fullName);
        var body = Layout(
            $"""
             <p>Hello {name},</p>
             <p>An account has been created for you on {SystemName}.</p>
             <p><b>Username:</b> {E(userName)}<br><b>Temporary password:</b> <code>{E(temporaryPassword)}</code></p>
             <p>Sign in at <a href="{E(loginUrl)}">{E(loginUrl)}</a>. You will be asked to choose a new password.
             The temporary password expires in {validHours} hours.</p>
             """,
            $"""
             <p>مرحبًا {name}،</p>
             <p>تم إنشاء حساب لك على {SystemName}.</p>
             <p><b>اسم المستخدم:</b> {E(userName)}<br><b>كلمة المرور المؤقتة:</b> <code dir="ltr">{E(temporaryPassword)}</code></p>
             <p>سجّل الدخول من <a href="{E(loginUrl)}">{E(loginUrl)}</a> وسيُطلب منك اختيار كلمة مرور جديدة.
             تنتهي صلاحية كلمة المرور المؤقتة خلال {validHours} ساعة.</p>
             """);

        return ($"{SystemName} - Your sign-in details | بيانات الدخول", body);
    }

    public static (string Subject, string Body) PasswordReset(string fullName, string resetUrl)
    {
        var name = E(fullName);
        var body = Layout(
            $"""
             <p>Hello {name},</p>
             <p>We received a request to reset your {SystemName} password.</p>
             <p><a href="{E(resetUrl)}">Choose a new password</a></p>
             <p>The link works once and expires in 1 hour. If you did not ask for it, ignore this email.</p>
             """,
            $"""
             <p>مرحبًا {name}،</p>
             <p>تلقينا طلبًا لإعادة تعيين كلمة مرور حسابك على {SystemName}.</p>
             <p><a href="{E(resetUrl)}">اختر كلمة مرور جديدة</a></p>
             <p>الرابط صالح لمرة واحدة وتنتهي صلاحيته خلال ساعة. إذا لم تطلب ذلك فتجاهل هذه الرسالة.</p>
             """);

        return ($"{SystemName} - Reset your password | إعادة تعيين كلمة المرور", body);
    }

    public static (string Subject, string Body) PasswordChanged(string fullName)
    {
        var name = E(fullName);
        var body = Layout(
            $"""
             <p>Hello {name},</p>
             <p>The password of your {SystemName} account was just changed.</p>
             <p>If this was not you, contact your manager immediately.</p>
             """,
            $"""
             <p>مرحبًا {name}،</p>
             <p>تم تغيير كلمة مرور حسابك على {SystemName} للتو.</p>
             <p>إذا لم تقم بذلك فتواصل مع مديرك فورًا.</p>
             """);

        return ($"{SystemName} - Password changed | تم تغيير كلمة المرور", body);
    }

    private static string Layout(string english, string arabic) =>
        $"""
         <div style="font-family:Segoe UI,Tahoma,Arial,sans-serif;font-size:14px;color:#1f2937;max-width:560px">
           <div dir="ltr">{english}</div>
           <hr style="border:none;border-top:1px solid #e5e7eb;margin:20px 0">
           <div dir="rtl">{arabic}</div>
         </div>
         """;

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
