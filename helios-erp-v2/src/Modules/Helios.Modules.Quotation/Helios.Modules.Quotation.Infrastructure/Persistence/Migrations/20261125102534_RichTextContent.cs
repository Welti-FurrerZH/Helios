using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RichTextContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Von Hand: Die Spalten führen ab jetzt formatierten Text (docs/druck/formatierte-texte.md).
            // Der bisherige reine Text wird je Zeile ein Absatz; die Zeichen &, < und > werden maskiert.
            // Die Änderungsstempel bleiben unberührt, damit die Übernahme die Zeile weiter als unverändert erkennt.
            // Die Bedingung am Schluss macht die Umwandlung wiederholbar: Bereits formatierter Text bleibt stehen.
            migrationBuilder.Sql("UPDATE quotation.contract_blocks SET text = '<p>' || replace(replace(replace(replace(replace(replace(text, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text <> '' AND text NOT LIKE '<p>%' AND text NOT LIKE '<ul>%' AND text NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE quotation.contract_blocks SET text_fr = '<p>' || replace(replace(replace(replace(replace(replace(text_fr, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text_fr <> '' AND text_fr NOT LIKE '<p>%' AND text_fr NOT LIKE '<ul>%' AND text_fr NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE quotation.contract_blocks SET text_it = '<p>' || replace(replace(replace(replace(replace(replace(text_it, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text_it <> '' AND text_it NOT LIKE '<p>%' AND text_it NOT LIKE '<ul>%' AND text_it NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE quotation.contract_blocks SET text_en = '<p>' || replace(replace(replace(replace(replace(replace(text_en, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text_en <> '' AND text_en NOT LIKE '<p>%' AND text_en NOT LIKE '<ul>%' AND text_en NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE quotation.mail_text_blocks SET body = '<p>' || replace(replace(replace(replace(replace(replace(body, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body <> '' AND body NOT LIKE '<p>%' AND body NOT LIKE '<ul>%' AND body NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE quotation.mail_text_blocks SET body_fr = '<p>' || replace(replace(replace(replace(replace(replace(body_fr, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body_fr <> '' AND body_fr NOT LIKE '<p>%' AND body_fr NOT LIKE '<ul>%' AND body_fr NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE quotation.mail_text_blocks SET body_it = '<p>' || replace(replace(replace(replace(replace(replace(body_it, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body_it <> '' AND body_it NOT LIKE '<p>%' AND body_it NOT LIKE '<ul>%' AND body_it NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE quotation.mail_text_blocks SET body_en = '<p>' || replace(replace(replace(replace(replace(replace(body_en, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body_en <> '' AND body_en NOT LIKE '<p>%' AND body_en NOT LIKE '<ul>%' AND body_en NOT LIKE '<ol>%';");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nicht umkehrbar: Aus formatiertem Text lässt sich der frühere reine Text nicht eindeutig zurückgewinnen.

        }
    }
}
