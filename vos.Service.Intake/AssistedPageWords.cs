namespace vos.Service.Intake;

public sealed record AssistedPageWords
{
    public required string Language { get; init; }
    public bool RightToLeft { get; init; }

    public required string EnterYourCode { get; init; }
    public required string CodeSentTo { get; init; }
    public required string OnlyIfYouAsked { get; init; }
    public required string SixFigureCode { get; init; }
    public required string ConfirmTheCode { get; init; }
    public required string CodeNotAccepted { get; init; }

    public required string AddressConfirmed { get; init; }
    public required string ReturnToTheAssistant { get; init; }
    public required string AddAFileFirst { get; init; }
    public required string BoundaryFile { get; init; }
    public required string AddTheFile { get; init; }

    public required string PageHasEnded { get; init; }
    public required string StartAgain { get; init; }

    private static readonly AssistedPageWords English = new()
    {
        Language = "en",
        EnterYourCode = "Enter your code",
        CodeSentTo = "An assistant asked to send a submission in your name. We sent a six-figure code to {0}.",
        OnlyIfYouAsked = "Type the code only if you asked the assistant for this yourself. If you did not, close this page.",
        SixFigureCode = "Six-figure code",
        ConfirmTheCode = "Confirm the code",
        CodeNotAccepted = "That code was not accepted. Check it, or ask for a new one.",
        AddressConfirmed = "Your address is confirmed",
        ReturnToTheAssistant = "You can close this page and return to the assistant.",
        AddAFileFirst = "If you have a file with the boundary of the land, you can add it here first.",
        BoundaryFile = "Boundary file",
        AddTheFile = "Add the file",
        PageHasEnded = "This page has ended",
        StartAgain = "Return to the assistant and ask it to start again.",
    };

    public static readonly IReadOnlyList<AssistedPageWords> EveryLanguage =
    [
        English,
        new()
        {
            Language = "de",
            EnterYourCode = "Geben Sie Ihren Code ein",
            CodeSentTo = "Ein Assistent möchte in Ihrem Namen eine Einreichung senden. Wir haben einen sechsstelligen Code an {0} gesendet.",
            OnlyIfYouAsked = "Geben Sie den Code nur ein, wenn Sie den Assistenten selbst darum gebeten haben. Schließen Sie sonst diese Seite.",
            SixFigureCode = "Sechsstelliger Code",
            ConfirmTheCode = "Code bestätigen",
            CodeNotAccepted = "Dieser Code wurde nicht angenommen. Prüfen Sie ihn oder fordern Sie einen neuen an.",
            AddressConfirmed = "Ihre Adresse ist bestätigt",
            ReturnToTheAssistant = "Sie können diese Seite schließen und zum Assistenten zurückkehren.",
            AddAFileFirst = "Wenn Sie eine Datei mit der Grenze des Grundstücks haben, können Sie sie vorher hier hinzufügen.",
            BoundaryFile = "Datei mit der Grenze",
            AddTheFile = "Datei hinzufügen",
            PageHasEnded = "Diese Seite ist abgelaufen",
            StartAgain = "Kehren Sie zum Assistenten zurück und bitten Sie ihn, neu zu beginnen.",
        },
        new()
        {
            Language = "es",
            EnterYourCode = "Introduzca su código",
            CodeSentTo = "Un asistente ha pedido enviar una solicitud en su nombre. Hemos enviado un código de seis cifras a {0}.",
            OnlyIfYouAsked = "Escriba el código solo si usted mismo se lo pidió al asistente. Si no fue así, cierre esta página.",
            SixFigureCode = "Código de seis cifras",
            ConfirmTheCode = "Confirmar el código",
            CodeNotAccepted = "Ese código no se ha aceptado. Compruébelo o pida uno nuevo.",
            AddressConfirmed = "Su dirección está confirmada",
            ReturnToTheAssistant = "Puede cerrar esta página y volver al asistente.",
            AddAFileFirst = "Si tiene un archivo con el límite del terreno, puede añadirlo aquí antes.",
            BoundaryFile = "Archivo del límite",
            AddTheFile = "Añadir el archivo",
            PageHasEnded = "Esta página ha caducado",
            StartAgain = "Vuelva al asistente y pídale que empiece de nuevo.",
        },
        new()
        {
            Language = "fr",
            EnterYourCode = "Saisissez votre code",
            CodeSentTo = "Un assistant a demandé à envoyer une demande en votre nom. Nous avons envoyé un code à six chiffres à {0}.",
            OnlyIfYouAsked = "Saisissez le code uniquement si vous l’avez vous-même demandé à l’assistant. Sinon, fermez cette page.",
            SixFigureCode = "Code à six chiffres",
            ConfirmTheCode = "Confirmer le code",
            CodeNotAccepted = "Ce code n’a pas été accepté. Vérifiez-le ou demandez-en un nouveau.",
            AddressConfirmed = "Votre adresse est confirmée",
            ReturnToTheAssistant = "Vous pouvez fermer cette page et revenir à l’assistant.",
            AddAFileFirst = "Si vous avez un fichier avec la limite du terrain, vous pouvez d’abord l’ajouter ici.",
            BoundaryFile = "Fichier de la limite",
            AddTheFile = "Ajouter le fichier",
            PageHasEnded = "Cette page a expiré",
            StartAgain = "Revenez à l’assistant et demandez-lui de recommencer.",
        },
        new()
        {
            Language = "it",
            EnterYourCode = "Inserisca il codice",
            CodeSentTo = "Un assistente ha chiesto di inviare una richiesta a suo nome. Abbiamo inviato un codice di sei cifre a {0}.",
            OnlyIfYouAsked = "Inserisca il codice solo se lo ha chiesto lei stesso all’assistente. In caso contrario, chiuda questa pagina.",
            SixFigureCode = "Codice di sei cifre",
            ConfirmTheCode = "Conferma il codice",
            CodeNotAccepted = "Quel codice non è stato accettato. Lo controlli o ne chieda uno nuovo.",
            AddressConfirmed = "Il suo indirizzo è confermato",
            ReturnToTheAssistant = "Può chiudere questa pagina e tornare all’assistente.",
            AddAFileFirst = "Se ha un file con il confine del terreno, può prima aggiungerlo qui.",
            BoundaryFile = "File del confine",
            AddTheFile = "Aggiungi il file",
            PageHasEnded = "Questa pagina è scaduta",
            StartAgain = "Torni all’assistente e gli chieda di ricominciare.",
        },
        new()
        {
            Language = "nl",
            EnterYourCode = "Voer uw code in",
            CodeSentTo = "Een assistent heeft gevraagd namens u een inzending te versturen. We hebben een code van zes cijfers gestuurd naar {0}.",
            OnlyIfYouAsked = "Voer de code alleen in als u dit zelf aan de assistent hebt gevraagd. Sluit anders deze pagina.",
            SixFigureCode = "Code van zes cijfers",
            ConfirmTheCode = "Code bevestigen",
            CodeNotAccepted = "Die code is niet geaccepteerd. Controleer hem of vraag een nieuwe aan.",
            AddressConfirmed = "Uw adres is bevestigd",
            ReturnToTheAssistant = "U kunt deze pagina sluiten en teruggaan naar de assistent.",
            AddAFileFirst = "Als u een bestand met de grens van het terrein hebt, kunt u dat hier eerst toevoegen.",
            BoundaryFile = "Bestand met de grens",
            AddTheFile = "Bestand toevoegen",
            PageHasEnded = "Deze pagina is verlopen",
            StartAgain = "Ga terug naar de assistent en vraag om opnieuw te beginnen.",
        },
        new()
        {
            Language = "ar",
            RightToLeft = true,
            EnterYourCode = "أدخل الرمز",
            CodeSentTo = "طلب مساعد إرسال طلب باسمك. أرسلنا رمزًا من ستة أرقام إلى {0}.",
            OnlyIfYouAsked = "أدخل الرمز فقط إذا طلبت ذلك من المساعد بنفسك. وإلا فأغلق هذه الصفحة.",
            SixFigureCode = "رمز من ستة أرقام",
            ConfirmTheCode = "تأكيد الرمز",
            CodeNotAccepted = "لم يُقبل هذا الرمز. تحقّق منه أو اطلب رمزًا جديدًا.",
            AddressConfirmed = "تم تأكيد عنوانك",
            ReturnToTheAssistant = "يمكنك إغلاق هذه الصفحة والعودة إلى المساعد.",
            AddAFileFirst = "إذا كان لديك ملف يحتوي على حدود الأرض، فيمكنك إضافته هنا أولًا.",
            BoundaryFile = "ملف الحدود",
            AddTheFile = "إضافة الملف",
            PageHasEnded = "انتهت صلاحية هذه الصفحة",
            StartAgain = "عُد إلى المساعد واطلب منه البدء من جديد.",
        },
    ];

    public static AssistedPageWords AskedForBy(HttpRequest request) =>
        request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(asked => asked.Quality ?? 1)
            .Select(asked => asked.Value.ToString().Split('-')[0])
            .Select(language => EveryLanguage.FirstOrDefault(words => words.Language.Equals(language, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(words => words is not null)
        ?? English;
}
