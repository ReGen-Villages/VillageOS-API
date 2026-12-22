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

    public required string NoBoundaryInTheFile { get; init; }
    public required string FileTooLarge { get; init; }
    public required string TryAgainLater { get; init; }

    public required string ChooseTheSites { get; init; }
    public required string FileIsNotKept { get; init; }
    public required string UnnamedArea { get; init; }
    public required string Hectares { get; init; }
    public required string UseTheseSites { get; init; }
    public required string OrAnotherFile { get; init; }
    public required string TickOneToMost { get; init; }
    public required string TooManyCorners { get; init; }
    public required string SitesAreReady { get; init; }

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
        NoBoundaryInTheFile = "No boundary could be read from that file. Add a KML, KMZ, GeoJSON or GPX file that holds the boundary of the land.",
        FileTooLarge = "That file is larger than {0} MB.",
        TryAgainLater = "The file cannot be taken at the moment. Try again in a few minutes.",
        ChooseTheSites = "Choose the sites to send",
        FileIsNotKept = "The sites are read from this file, but the file itself will not be kept, because this platform has no place for files.",
        UnnamedArea = "Unnamed area",
        Hectares = "hectares",
        UseTheseSites = "Use the ticked sites",
        OrAnotherFile = "You can also add another file in place of this one.",
        TickOneToMost = "Tick at least one site. The most that can be sent together is {0}.",
        TooManyCorners = "A shape in that file has more than {0} corners. Add a file with a simpler boundary.",
        SitesAreReady = "Your choice is saved",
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
            NoBoundaryInTheFile = "Aus dieser Datei konnte keine Grenze gelesen werden. Fügen Sie eine KML-, KMZ-, GeoJSON- oder GPX-Datei mit der Grenze des Grundstücks hinzu.",
            FileTooLarge = "Diese Datei ist größer als {0} MB.",
            TryAgainLater = "Die Datei kann im Moment nicht angenommen werden. Versuchen Sie es in einigen Minuten erneut.",
            ChooseTheSites = "Wählen Sie die Standorte, die gesendet werden sollen",
            FileIsNotKept = "Die Standorte werden aus dieser Datei gelesen, aber die Datei selbst wird nicht aufbewahrt, weil diese Plattform keinen Platz für Dateien hat.",
            UnnamedArea = "Unbenannte Fläche",
            Hectares = "Hektar",
            UseTheseSites = "Ausgewählte Standorte verwenden",
            OrAnotherFile = "Sie können stattdessen auch eine andere Datei hinzufügen.",
            TickOneToMost = "Wählen Sie mindestens einen Standort aus. Höchstens {0} können zusammen gesendet werden.",
            TooManyCorners = "Eine Form in dieser Datei hat mehr als {0} Eckpunkte. Fügen Sie eine Datei mit einer einfacheren Grenze hinzu.",
            SitesAreReady = "Ihre Auswahl ist gespeichert",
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
            NoBoundaryInTheFile = "No se ha podido leer ningún límite en ese archivo. Añada un archivo KML, KMZ, GeoJSON o GPX que contenga el límite del terreno.",
            FileTooLarge = "Ese archivo ocupa más de {0} MB.",
            TryAgainLater = "El archivo no se puede recibir en este momento. Inténtelo de nuevo dentro de unos minutos.",
            ChooseTheSites = "Elija los terrenos que quiere enviar",
            FileIsNotKept = "Los terrenos se leen de este archivo, pero el archivo en sí no se conservará, porque esta plataforma no tiene un lugar para archivos.",
            UnnamedArea = "Área sin nombre",
            Hectares = "hectáreas",
            UseTheseSites = "Usar los terrenos marcados",
            OrAnotherFile = "También puede añadir otro archivo en lugar de este.",
            TickOneToMost = "Marque al menos un terreno. Se pueden enviar como máximo {0} a la vez.",
            TooManyCorners = "Una forma de ese archivo tiene más de {0} vértices. Añada un archivo con un límite más sencillo.",
            SitesAreReady = "Su elección se ha guardado",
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
            NoBoundaryInTheFile = "Aucune limite n’a pu être lue dans ce fichier. Ajoutez un fichier KML, KMZ, GeoJSON ou GPX qui contient la limite du terrain.",
            FileTooLarge = "Ce fichier dépasse {0} Mo.",
            TryAgainLater = "Le fichier ne peut pas être reçu pour le moment. Réessayez dans quelques minutes.",
            ChooseTheSites = "Choisissez les terrains à envoyer",
            FileIsNotKept = "Les terrains sont lus dans ce fichier, mais le fichier lui-même ne sera pas conservé, car cette plateforme n’a pas de place pour les fichiers.",
            UnnamedArea = "Zone sans nom",
            Hectares = "ha",
            UseTheseSites = "Utiliser les terrains cochés",
            OrAnotherFile = "Vous pouvez aussi ajouter un autre fichier à la place de celui-ci.",
            TickOneToMost = "Cochez au moins un terrain. {0} au plus peuvent être envoyés ensemble.",
            TooManyCorners = "Une forme de ce fichier a plus de {0} sommets. Ajoutez un fichier avec une limite plus simple.",
            SitesAreReady = "Votre choix est enregistré",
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
            NoBoundaryInTheFile = "Non è stato possibile leggere alcun confine da quel file. Aggiunga un file KML, KMZ, GeoJSON o GPX che contenga il confine del terreno.",
            FileTooLarge = "Quel file supera i {0} MB.",
            TryAgainLater = "Il file non può essere ricevuto in questo momento. Riprovi tra qualche minuto.",
            ChooseTheSites = "Scelga i terreni da inviare",
            FileIsNotKept = "I terreni vengono letti da questo file, ma il file stesso non verrà conservato, perché questa piattaforma non ha un posto per i file.",
            UnnamedArea = "Area senza nome",
            Hectares = "ettari",
            UseTheseSites = "Usa i terreni selezionati",
            OrAnotherFile = "Può anche aggiungere un altro file al posto di questo.",
            TickOneToMost = "Selezioni almeno un terreno. Se ne possono inviare insieme al massimo {0}.",
            TooManyCorners = "Una forma in quel file ha più di {0} vertici. Aggiunga un file con un confine più semplice.",
            SitesAreReady = "La sua scelta è salvata",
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
            NoBoundaryInTheFile = "Uit dat bestand kon geen grens worden gelezen. Voeg een KML-, KMZ-, GeoJSON- of GPX-bestand toe met de grens van het terrein.",
            FileTooLarge = "Dat bestand is groter dan {0} MB.",
            TryAgainLater = "Het bestand kan op dit moment niet worden ontvangen. Probeer het over een paar minuten opnieuw.",
            ChooseTheSites = "Kies de terreinen die u wilt versturen",
            FileIsNotKept = "De terreinen worden uit dit bestand gelezen, maar het bestand zelf wordt niet bewaard, omdat dit platform geen plaats voor bestanden heeft.",
            UnnamedArea = "Naamloos gebied",
            Hectares = "hectare",
            UseTheseSites = "Aangevinkte terreinen gebruiken",
            OrAnotherFile = "U kunt ook een ander bestand toevoegen in plaats van dit bestand.",
            TickOneToMost = "Vink minstens één terrein aan. Er kunnen er hoogstens {0} samen worden verstuurd.",
            TooManyCorners = "Een vorm in dat bestand heeft meer dan {0} hoekpunten. Voeg een bestand met een eenvoudigere grens toe.",
            SitesAreReady = "Uw keuze is opgeslagen",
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
            NoBoundaryInTheFile = "تعذّرت قراءة أي حدود من هذا الملف. أضف ملف KML أو KMZ أو GeoJSON أو GPX يحتوي على حدود الأرض.",
            FileTooLarge = "حجم هذا الملف أكبر من {0} ميغابايت.",
            TryAgainLater = "لا يمكن استلام الملف في الوقت الحالي. حاول مرة أخرى بعد بضع دقائق.",
            ChooseTheSites = "اختر المواقع التي تريد إرسالها",
            FileIsNotKept = "تُقرأ المواقع من هذا الملف، لكن الملف نفسه لن يُحفظ، لأن هذه المنصة لا تملك مكانًا للملفات.",
            UnnamedArea = "منطقة بلا اسم",
            Hectares = "هكتار",
            UseTheseSites = "استخدام المواقع المحددة",
            OrAnotherFile = "يمكنك أيضًا إضافة ملف آخر بدلًا من هذا الملف.",
            TickOneToMost = "حدّد موقعًا واحدًا على الأقل. يمكن إرسال {0} على الأكثر معًا.",
            TooManyCorners = "يحتوي أحد الأشكال في ذلك الملف على أكثر من {0} زاوية. أضف ملفًا بحدود أبسط.",
            SitesAreReady = "تم حفظ اختيارك",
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
