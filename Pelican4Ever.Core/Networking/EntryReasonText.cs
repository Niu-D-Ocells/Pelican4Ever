using System;
using System.Collections.Generic;

namespace Pelican4Ever.Core.Networking
{
    /// <summary>Reconoce los motivos por los que el valle no deja entrar, para mostrarlos en el idioma del jugador.</summary>
    public static class EntryReasonText
    {
        public const string CodeToken = "{{code}}";

        public static readonly IReadOnlyList<string> Keys = new[]
        {
            "entry.not_invited",
            "entry.outdated",
            "entry.already_here",
            "entry.revoked",
            "entry.banned",
            "entry.write_code",
            "admission.queue_full"
        };

        /// <summary>
        /// Compara <paramref name="message"/> con un texto traducido. Si el texto empieza por <c>{{code}}</c>,
        /// devuelve en <paramref name="code"/> lo que ocupa su lugar.
        /// </summary>
        public static bool TryMatch(string template, string message, out string code)
        {
            code = string.Empty;
            if (string.IsNullOrEmpty(template) || string.IsNullOrEmpty(message))
                return false;

            if (!template.StartsWith(CodeToken, StringComparison.Ordinal))
                return string.Equals(template, message, StringComparison.Ordinal);

            string rest = template.Substring(CodeToken.Length);
            if (message.Length <= rest.Length || !message.EndsWith(rest, StringComparison.Ordinal))
                return false;

            code = message.Substring(0, message.Length - rest.Length);
            return true;
        }
    }
}
