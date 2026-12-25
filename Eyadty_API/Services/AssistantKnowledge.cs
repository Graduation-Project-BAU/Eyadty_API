using System.Text.RegularExpressions;
using Eyadty_API.DTOs.Assistant;

namespace Eyadty_API.Services;

public static class AssistantKnowledge
{
    public static string Normalize(string text) => Regex.Replace(text.ToLowerInvariant()
        .Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ى', 'ي').Replace('ة', 'ه'), @"[\p{M}]", "");

    public static AssistantReply Answer(string message, string language)
    {
        var text = Normalize(message);
        var ar = language == "ar";
        bool Has(params string[] words) => words.Any(word => text.Contains(Normalize(word)));
        AssistantReply Reply(string intent, string arabic, string english, string path, string labelAr, string labelEn) =>
            new(intent, ar ? arabic : english, [new(ar ? labelAr : labelEn, path)]);
        if (Has("طوارئ", "لا استطيع التنفس", "مش قادر اتنفس", "emergency", "cannot breathe", "chest pain", "الم صدر شديد"))
            return new("emergency", ar ? "إذا كانت الحالة طارئة، تواصل فورًا مع خدمات الطوارئ المحلية. هذا المساعد لا يقيّم الحالات الطبية ولا يصلح للطوارئ." : "For an emergency, contact local emergency services immediately. This assistant cannot assess medical conditions or provide emergency care.", []);
        if (Has("كلمة السر", "كلمه المرور", "كلمة المرور", "باسورد", "password"))
            return Reply("password", "تقدر تطلب رمز تغيير كلمة السر من صفحة استعادة الحساب. لا ترسل كلمة السر أو رمز التحقق بالمحادثة.", "Request a reset code on the password recovery page. Never send passwords or verification codes in this chat.", "/forgot-password", "استعادة كلمة السر", "Reset password");
        if (Has("تفعيل", "تأكيد البريد", "تاكيد الايميل", "confirm email", "verify email"))
            return Reply("confirmation", "افتح صفحة تأكيد البريد وأدخل الرمز الذي وصلك على الإيميل. لا ترسل الرمز هنا.", "Use the email confirmation page to enter the code sent to your email. Do not share the code here.", "/confirm-email", "تأكيد البريد", "Confirm email");
        if (Has("وصفاتي", "وصفه", "وصفة", "prescription"))
            return Reply("prescriptions", "وصفاتك بتلاقيها بحساب المريض. الطبيب وحده يحدد الأدوية والجرعات؛ المساعد لا يغير الوصفات.", "Find prescriptions in your patient account. Your doctor determines medication and doses; this assistant does not change prescriptions.", "/my-prescriptions", "وصفاتي", "My prescriptions");
        if (Has("موعدي", "مواعيدي", "حجزي", "الموعد القادم", "الموعد الجاي", "my appointment", "my booking", "next appointment"))
            return Reply("nextAppointment", "إذا كنت مسجل دخول كمريض، تقدر تشوف موعدك القادم أدناه أو تفتح جميع مواعيدك.", "If signed in as a patient, see your next appointment below or open your appointments.", "/my-appointments", "مواعيدي", "My appointments");
        if (Has("الغاء", "إلغاء", "cancel"))
            return Reply("cancel", "افتح مواعيدي، واختَر إلغاء للموعد المسموح إلغاؤه، ثم أكّد الإلغاء. المساعد لا يلغي أي موعد تلقائيًا.", "Open My appointments, choose an eligible booking and confirm cancellation. The assistant never cancels bookings automatically.", "/my-appointments", "مواعيدي", "My appointments");
        if (Has("موقع", "اوصل", "وين العياده", "عنوان", "location", "directions", "address"))
            return Reply("location", "صفحة الوصول للعيادة تعرض موقع عيادتي. عند اختيار تحديد موقعي، تظهر الطرق المتاحة والمسافة والوقت التقديري.", "The location page shows Eyadty. Choose Use my location to view available routes, distance and estimated travel time.", "/location", "الوصول للعيادة", "Get directions");
        if (Has("سعر", "اسعار", "تأمين", "تامين", "price", "cost", "insurance"))
            return new("unknown", ar ? "ما عندي معلومات معتمدة عن الأسعار أو التأمين. تأكد من العيادة قبل الحجز." : "I do not have verified prices or insurance information. Confirm with the clinic before booking.", []);
        if (Has("توقيت", "timezone", "time zone"))
            return Reply("timezone", "الدوام والمواعيد معروضين بتوقيت عمّان Asia/Amman.", "Schedules and appointments use Asia/Amman clinic time.", "/doctors", "الأطباء", "Doctors");
        if (Has("متاح", "فاضي", "بكرا", "بكره", "غدا", "اليوم", "available", "availability", "tomorrow", "today"))
            return Reply("availability", "اختَر الطبيب لعرض الأوقات المتاحة بتاريخ محدد. الأوقات بتتغير، والحجز يحتاج تأكيدًا من صفحة الطبيب.", "Choose a doctor to check available times for a date. Availability can change; confirm bookings on the doctor page.", "/doctors", "جميع الأطباء", "All doctors");
        if (Has("دوام", "ساعات", "متى الدكتور", "hours", "schedule"))
            return Reply("hours", "اختَر الطبيب لعرض دوامه الأسبوعي المحفوظ. جميع الأوقات بتوقيت عمّان.", "Choose a doctor to view their saved weekly hours. All times use Asia/Amman.", "/doctors", "جميع الأطباء", "All doctors");
        if (Has("قسم", "اقسام", "تخصص", "department", "specialt"))
            return Reply("departments", "بتقدر تتصفح الأقسام وتختار الطبيب حسب التخصص. المساعد لا يحدد التخصص المناسب بناءً على أعراضك.", "Browse departments and doctors by specialty. This assistant does not determine the right specialty from symptoms.", "/departments", "الأقسام", "Departments");
        if (Has("تقييم", "احسن", "افضل", "rating", "best doctor"))
            return Reply("ratings", "الرئيسية تعرض أعلى الأطباء تقييمًا حسب تقييمات المرضى وعددها. أي تقييم تجريبي مميّز بوضوح، والتقييم ليس حكمًا على الجودة الطبية.", "The homepage shows top-rated doctors using patient averages and counts. Demo ratings are labeled; ratings do not establish clinical quality.", "/", "الأعلى تقييمًا", "Top-rated doctors");
        if (Has("حجز", "احجز", "book"))
            return Reply("booking", "افتح صفحة الطبيب، اختَر التاريخ والوقت المتاح، وسجّل دخول كمريض ثم أكّد الحجز. المساعد لا يحجز تلقائيًا.", "Open a doctor profile, choose a date and available time, sign in as a patient and confirm the booking. The assistant does not book automatically.", "/doctors", "اختيار طبيب", "Choose a doctor");
        if (Has("دكتور", "طبيب", "doctor"))
            return Reply("doctors", "اكتب اسم الطبيب أو اختَر من القائمة. بتقدر تفتح ملفه للدوام والحجز.", "Enter a doctor name or select from the list. Open their profile for hours and booking.", "/doctors", "جميع الأطباء", "All doctors");
        if (Has("وجع", "اعراض", "دواء", "جرعه", "تشخيص", "pain", "symptom", "medicine", "dose", "diagnos") || Regex.IsMatch(text, @"\bالم\b"))
            return Reply("medical", "أنا مساعد لخدمات عيادتي، وما بقدر أشخّص الأعراض أو أوصي بدواء أو جرعة. اسأل طبيبًا مختصًا، وللحالة الطارئة تواصل مع خدمات الطوارئ المحلية.", "I help with Eyadty services and cannot diagnose symptoms or recommend medication or doses. Consult a qualified clinician; for emergencies contact local emergency services.", "/doctors", "الأطباء", "Doctors");
        return new("unknown", ar ? "بقدر أساعدك بالحجز، الأطباء، الدوام، الوصول للعيادة، ومواعيدك. اختَر موضوعًا أو أعد صياغة سؤالك. لا تشارك معلومات طبية حساسة أو رموز تحقق." : "I can help with booking, doctors, hours, directions and your appointments. Choose a topic or rephrase your question. Do not share sensitive medical information or verification codes.", []);
    }
}
