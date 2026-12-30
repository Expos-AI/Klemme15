# Sicherheit, Rechtliches und Transparenz

Klemme15 spricht mit den Steuergeräten in Ihrem Auto. Das meiste wird nur gelesen, aber einige Funktionen schalten Bauteile ein oder schreiben in ein Steuergerät. Diese Seite sagt klar, was das für Sie bedeutet, was Klemme15 tut und nicht tut, auf wessen Arbeit es aufbaut und wie es entsteht. Die App zeigt denselben Text unter **Sicherheit, Rechtliches und Datenschutz** und bittet Sie, die Kurzfassung einmal zu lesen, bevor Sie anfangen.

Dies ist eine Übersetzung. Weicht sie vom [englischen Original](../LEGAL.md) ab, gilt das Original.

## Kurz gesagt

- Klemme15 ist kostenlos und kommt ohne Gewährleistung. Sie nutzen es auf eigenes Risiko und sind für Ihr Auto selbst verantwortlich.
- Arbeiten Sie sicher: geparkt, Handbremse angezogen, mit einem Batterieladegerät bei allem, was schreibt, und bedienen Sie den Laptop nie beim Fahren.
- Als experimentell markierte Funktionen sind noch nicht am echten Auto bestätigt. Sie sind aus, bis Sie sie einschalten.
- Klemme15 flasht nie Steuergeräte, fasst nie Schlüssel oder Wegfahrsperre an und ändert nie den Kilometerstand.
- Es ist keine BMW-Software enthalten. Wenn Sie eigene BMW-Dateien nutzen, müssen Sie selbst das Recht dazu haben.
- Fehlerbedeutungen sind Recherche, kein Urteil. Bremsen, Airbags und Lenkung gehören in die Hände einer Fachwerkstatt.
- Nichts über Ihr Auto verlässt Ihren Computer, außer Sie teilen es selbst.
- Klemme15 ist nicht mit der BMW AG verbunden. Es ist ein unabhängiges Projekt eines einzelnen Autobesitzers, mit Hilfe von AI-Programmierwerkzeugen (KI) gebaut, und der gesamte Quellcode ist öffentlich.

## Keine Gewährleistung: Sie nutzen es auf eigenes Risiko

Klemme15 ist freie Software unter der GNU General Public License, Version 3. Wie diese Lizenz sagt (Abschnitte 15 und 16), kommt es **ohne jede Gewährleistung**, soweit das Gesetz es zulässt: weder dafür, dass es funktioniert, noch dafür, dass es zu Ihrem Auto passt, noch dafür, dass seine Angaben stimmen. Soweit das Gesetz es zulässt, haften weder der Autor noch andere, die zu Klemme15 beitragen, für Schäden durch die Nutzung, sei es an Ihrem Auto, Ihrem Computer, Ihren Daten oder an etwas anderem.

Sie entscheiden, was Sie an Ihrem Auto ausführen, und sind für das Ergebnis verantwortlich. Sind Sie sich bei einem Schritt nicht sicher, hören Sie auf und fragen Sie jemanden, der sich auskennt, oder eine Werkstatt.

Diese Seite nimmt Ihnen kein Recht, das Ihnen die Lizenz gibt, und fügt ihr keine Bedingungen hinzu: Sie dürfen Klemme15 weiterhin nach der GPL nutzen, untersuchen, ändern und weitergeben.

## Sicher am Auto arbeiten

- Parken Sie sicher. Ebener Boden, Automatik in P oder Schaltgetriebe im Leerlauf, Handbremse angezogen. Halten Sie bei Tests mit laufendem Motor Hände, Haare, Kleidung und Kabel von Lüfter und Riemen fern, und lassen Sie den Motor nur im Freien oder bei guter Belüftung laufen, nie in einer geschlossenen Garage.
- Halten Sie die Spannung hoch bei allem, was schreibt. Codieren, Codierung wiederherstellen, Fehler löschen und die meisten Servicefunktionen schreiben in ein Steuergerät. Ein Spannungseinbruch beim Schreiben kann ein Steuergerät hinterlassen, das nicht mehr funktioniert. Nehmen Sie dafür ein richtiges Batterieladegerät oder Netzteil (keinen Starthilfe-Akku), und ziehen Sie das Kabel nicht ab, klappen Sie den Laptop nicht zu und schalten Sie die Zündung nicht aus, bis Klemme15 fertig meldet. Klemme15 prüft vorher die Spannung und weigert sich unterhalb seiner Grenzen (unter 10,5 V wird in kein Steuergerät geschrieben; Codieren braucht 12,5 V, das Fußraummodul FRM3 13,0 V), aber es kann nicht sehen, ob eine Batterie gleich aufgibt.
- Das Fußraummodul (FRM3) der E-Reihe ist dafür bekannt, dass es seine Daten zerstört, wenn die Spannung beim Schreiben einbricht. Klemme15 wendet darauf strengere Spannungsregeln an, ebenso auf jedes Fußraummodul, das es nicht erkennen kann.
- Bedienen Sie den Laptop nie beim Fahren. Starten Sie den Ghost Hunter und Live-Aufzeichnungen im Stand, legen Sie den Laptop so hin, dass er nicht rutschen oder herumfliegen kann, und beenden Sie sie erst, wenn Sie wieder geparkt haben. Noch besser: Lassen Sie das einen Beifahrer machen. Halten Sie sich an die Verkehrsregeln: Kein Test ist einen Unfall wert.
- Airbags, Bremsen und Lenkung sind Sicherheitssysteme. Ihre Fehler auszulesen ist in Ordnung. Sie zu reparieren ist Arbeit für ausgebildete Leute: Ein Airbag kann bei Arbeiten an seiner Verkabelung auslösen, und Fehler an Bremsen oder Lenkung können töten.
- Funktionen, die ein Bauteil einschalten (Pumpen, Lüfter, Ventile, der Stufentest der Wasserpumpe), lassen es kurz laufen und schalten es wieder ab. Klingt oder riecht etwas falsch, drücken Sie Stopp und schalten Sie die Zündung aus.

## Experimentelle Funktionen

Eine Funktion ist **experimentell**, bis sie mit Klemme15 an einem Auto bestätigt wurde. Experimentelle Funktionen folgen BMWs dokumentierten Abläufen so genau, wie Klemme15 sie beschreiben kann, wurden aber nicht an jeder Steuergeräteversion bestätigt. Sie sind aus, bis Sie sie auf der Seite Service einschalten, und jede sagt, was sie tut, was sie braucht und was Sie danach prüfen sollten. Durch einen Testbericht wird eine Funktion zur bestätigten Funktion.

## Was Klemme15 nie tut

- Kein Flashen: Es überschreibt nie die Software eines Steuergeräts.
- Keine Arbeiten an Wegfahrsperre oder Schlüsseln: Schlüssel, die Wegfahrsperre und ihr geheimer Schlüssel (ISN) werden nie gelesen oder geändert. Der einzige Schreibzugriff auf das Schlüsselsteuergerät (CAS) ist das Löschen der Ereigniszähler des Lenkradschlosses, ein dokumentierter Servicejob.
- Keine Änderung des Kilometerstands: Der gespeicherte Kilometerstand wird gelesen, nie geschrieben. Die Kilometerprüfung für Gebrauchtwagen liest die Werte, die sich die Steuergeräte merken (die eigenen Zähler von Motorsteuergerät und Kombiinstrument und den Kilometerstand, bei dem jedes Steuergerät zuletzt programmiert wurde), mit reinen Lesejobs und vergleicht sie. Eine professionelle Manipulation, die auch diese Steuergeräte zurücksetzt, kann die Prüfung trotzdem bestehen.
- Auch eingetippte Jobs werden geprüft. Die Seite Experte und die Befehlszeile führen Jobs aus Ihren eigenen BMW-Dateien aus, und Klemme15 verweigert jeden, der ein Steuergerät flashen, Schlüssel oder Wegfahrsperre lesen oder ändern, den Kilometerstand ändern oder in das Schlüsselsteuergerät schreiben würde (außer dem Löschen der Zähler des Lenkradschlosses). Auf der Seite Experte läuft ein Job, der mehr tut als lesen, nur mit eingeschaltetem Experimentell-Schalter, nach Ihrer Bestätigung und mit derselben Batterieprüfung wie die Servicefunktionen.
- Keine Hilfe beim Umgehen von Abgas- oder Sicherheitstechnik. Dass Ihr Auto dort, wo Sie fahren, legal und verkehrssicher ist, liegt in Ihrer Verantwortung. Codiervorlagen ändern Einstellungen für Komfort, Kombiinstrument und Licht (etwa die Lampenwarnungen nach einem LED-Umbau); Motor, Abgas, Airbag, Bremsen und Stabilitätssysteme fassen sie nicht an. Stellen Sie sicher, dass eingebaute Leuchten dort, wo Sie fahren, legal sind und funktionieren: Bei ausgeschalteter Lampenwarnung sagt Ihnen das Auto nicht, wenn eine ausfällt.

## Urheberrecht und BMWs Software

Klemme15 ist von Grund auf neu geschrieben und enthält **keine BMW-Software und keine BMW-Datendateien**. Es entschlüsselt oder entpackt keine BMW-Programme und verlinkt keine inoffiziellen Kopien davon.

- Ihre eigenen BMW-Dateien. Wenn Sie Klemme15 auf eine Installation von ISTA, INPA, EDIABAS oder NCS Expert verweisen, liest es diese Dateien auf Ihrem Computer und kopiert oder überträgt sie nie. Ob Sie sie nutzen dürfen, ist eine Sache zwischen Ihnen und BMW. Werkstätten bekommen BMWs Software legal über BMWs Aftersales-Portal.
- Die Fehlerdatenbank. Der optionale Download von BMWs Fehlertexten und Motorwerten kommt von [bmw-unified-db](https://github.com/gediz/bmw-unified-db), einem unabhängigen Gemeinschaftsprojekt. Dieses Projekt beschreibt die Daten als von BMWs eigenen abgeleitet und von BMW urheberrechtlich geschützt, veröffentlicht für Interoperabilität und das Recht auf Reparatur. Klemme15 enthält und hostet sie nicht: Es lädt sie nur auf Ihren Wunsch von diesem Projekt, nachdem es Ihnen diesen Hinweis einmal gezeigt hat, und prüft die Prüfsumme. Ob und zu welchen Bedingungen Sie sie an Ihrem Wohnort nutzen dürfen, liegt in Ihrer Verantwortung. Klemme15 funktioniert auch ohne sie.
- Namen und Nummern. Um mit einem Steuergerät zu sprechen, muss Klemme15 dessen Adresse und die Namen seiner Jobs und Werte verwenden. Das sind Tatsachen darüber, wie das Auto funktioniert. Klemme15 führt nur die auf, die es nutzt, nachgeschlagen in öffentlicher Dokumentation und in bmw-unified-db, und kopiert keine Texte oder Tabellen von BMW. Eine automatische Prüfung bestätigt bei jeder Änderung, dass das Repository keine Programm- oder Datendateien von BMW enthält.
- EdiabasLib. Der EDIABAS-Modus nutzt [EdiabasLib](https://github.com/uholeschak/ediabaslib), eine quelloffene Neuimplementierung von EDIABAS, unter deren eigener Lizenz.
- Schriften und Bibliotheken. Die Schriften Barlow und Sofia Sans werden unter der SIL Open Font License verwendet; die Oberfläche ist mit Avalonia (MIT-Lizenz) gebaut. Jeder Bestandteil behält seine eigene Lizenz.

## Das Recht, kurz gefasst

Dies ist eine einfache Zusammenfassung der Regeln, nach denen Klemme15 gebaut ist, für die Vereinigten Staaten, Stand Ende 2026. Sie beschreibt nicht das Recht in Deutschland, Österreich oder der Schweiz. Sie ist keine Rechtsberatung, die Gesetze unterscheiden sich von Land zu Land und ändern sich: Prüfen Sie die Regeln an Ihrem Wohnort.

- Reparatur und Diagnose. Die Ausnahme des U.S. Copyright Office zu Abschnitt 1201 des DMCA, erneuert im [Oktober 2024](https://www.federalregister.gov/documents/2024/10/28/2024-24563/exemption-to-prohibition-on-circumvention-of-copyright-protection-systems-for-access-control), erlaubt Fahrzeughaltern und denen, die für sie handeln, Zugriffssperren der Fahrzeugsoftware zu umgehen, um sie zu diagnostizieren, zu reparieren oder rechtmäßig zu ändern. Klemme15 braucht diese Ausnahme für das, was es tut, nicht: Es spricht über die dokumentierten Diagnoseprotokolle mit dem Auto und entschlüsselt oder entsperrt nie BMWs Programme.
- Abgas. Der Clean Air Act verbietet, die Abgasreinigung eines Fahrzeugs auszubauen oder abzuschalten, und die EPA setzt das weiterhin durch ([EPA-Richtlinie zu Manipulationen](https://www.epa.gov/enforcement/epa-tampering-policy-epa-enforcement-policy-vehicle-and-engine-tampering-and)). Klemme15 hat keine Funktion, die Abgastechnik abschaltet, entfernt oder verbirgt.
- Kilometerstand. US-Bundesrecht verbietet, den gespeicherten Kilometerstand eines Fahrzeugs zu ändern ([49 U.S.C. § 32703](https://www.law.cornell.edu/uscode/text/49/32703)). Klemme15 liest den Kilometerstand nur.
- Marken. BMW, ISTA oder INPA zu nennen, um zu sagen, womit Klemme15 funktioniert, ist erlaubt, solange es stimmt und nicht den Eindruck erweckt, BMW unterstütze es ([nominative fair use](https://www.inta.org/fact-sheets/fair-use-of-trademarks-intended-for-a-non-legal-audience/)). Deshalb verwendet Klemme15 BMWs Namen nur als einfachen Text, nie die Logos, und sagt überall, dass es nicht mit BMW verbunden ist.

## Marken

BMW, ISTA, INPA, NCS Expert und EDIABAS sind Marken der BMW AG. Klemme15 ist ein unabhängiges Projekt. Es ist nicht mit der BMW AG verbunden und wird von ihr weder empfohlen noch unterstützt, und BMWs Namen erscheinen nur, um zu sagen, mit welchen Autos und Werkzeugen Klemme15 funktioniert.

Der Name „Klemme15“ und das Logo gehören zu diesem Projekt. Die Lizenz erlaubt es, den Code zu ändern und weiterzugeben, aber eine geänderte Version braucht einen eigenen Namen und ein eigenes Logo ([Name und Logo, auf Englisch](../NAME-AND-LOGO.md)).

## Wie gut die Angaben sind

Fehlerbedeutungen, Tipps, Anleitungen und Prüfketten stammen aus öffentlicher Recherche von Autobesitzern und Mechanikern, in eigenen Worten von Klemme15 geschrieben, mit Quellen, und jede sagt, wie sicher sie ist. Sie können für Ihr Auto falsch sein. Nehmen Sie sie als gut informierten Ausgangspunkt, prüfen Sie die Quellen und bestätigen Sie eine Diagnose, bevor Sie Teile kaufen. Testergebnisse sind Hinweise nach den Faustregeln von Klemme15, keine Garantie.

## Datenschutz

Klemme15 läuft auf Ihrem Computer, ohne Konto, ohne Server und ohne Analyse. Es geht nur online, wenn Sie es verlangen (Fehlerdatenbank oder Codierkarten laden, einen Fehlertext übersetzen, nach einem Teil suchen, einen Link öffnen, nach einer neueren Version suchen, sie mit „Jetzt aktualisieren“ installieren, oder beim Start suchen, wenn Sie zugestimmt haben), und sendet nie von sich aus etwas über Ihr Auto. Was es auf Ihrem Computer speichert, wo, und was in Dateien steht, die Sie teilen, steht in der [Datenschutzerklärung](../../PRIVACY.md) (auf Englisch). Die Fahrgestellnummer wird in Forenbeiträgen, Momentaufnahmen, Mitschnitten und im Verlauf weggelassen (die Datenschutzerklärung nennt die eine Ausnahme, ein Verkehrsprotokoll, das Sie bewusst beilegen).

## Wie Klemme15 entsteht

Klemme15 wird von Kindric Castro, der selbst einen E90 besitzt, entworfen, geschrieben und gepflegt. KI-Programmierassistenten helfen dabei, Teile des Codes, der Dokumentation und der Recherche hinter den Daten zu schreiben. Damit das ehrlich bleibt:

- Der gesamte Quellcode ist auf GitHub öffentlich, jeder kann also genau nachlesen, was er tut.
- Automatische Prüfungen lassen den Build scheitern, wenn der Code eine Website nennt, die nicht in der Datenschutzerklärung steht, eine Analysebibliothek enthält oder Daten an einen Server sendet.
- Jede Änderung wird vor der Veröffentlichung automatisch unter Windows, macOS und Linux gebaut und getestet, und Veröffentlichungen kommen mit Prüfsummen und signiertem Herkunftsnachweis.
- Angaben über Autos (Fehlerbedeutungen, Jobs, Wertnamen) nennen ihre Quellen, und alles, was ein Bauteil ansteuert oder in ein Steuergerät schreibt, bleibt experimentell, bis es an einem Auto bestätigt wurde.

## Fragen und Probleme

- Fehler und Fragen: [Issue eröffnen](https://github.com/Expos-AI/Klemme15/issues/new/choose).
- Sicherheitsprobleme: siehe [SECURITY.md](../../SECURITY.md) (auf Englisch).
- Die vollständige Lizenz: [LICENSE](../../LICENSE) (auf Englisch).

*Diese Seite erklärt, wie Klemme15 gedacht ist. Sie ist keine Rechtsberatung.*
