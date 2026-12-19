using System.Net.Mail;
using System.Reflection;
using System.Text;
using Microsoft.Maui.ApplicationModel.Communication;

namespace VocaLens.Services;

/// <summary>Sends feedback by email.</summary>
internal interface IFeedbackEmail
{
    /// <summary>The address feedback goes to, or null when none is set in the build.</summary>
    string? Recipient { get; }

    /// <summary>Opens the mail app with a feedback message to the recipient.</summary>
    Task ComposeAsync(string recipient, string diagnostics);
}

/// <summary>Opens the mail app with a feedback message and optional diagnostics.</summary>
internal sealed class FeedbackEmail : IFeedbackEmail
{
    private const string Subject = "VocaLens feedback";
    private const string AttachmentName = "vocalens-diagnostics.txt";

    /// <inheritdoc/>
    public string? Recipient
    {
        get
        {
            string? configured = typeof(FeedbackEmail).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "VocaLensFeedbackEmail")?.Value?.Trim();
            return configured != null && MailAddress.TryCreate(configured, out var address) && address.Address == configured &&
                configured.IndexOfAny(['\r', '\n']) < 0 ? address.Address : null;
        }
    }

    /// <inheritdoc/>
    public async Task ComposeAsync(string recipient, string diagnostics)
    {
        string directory = Path.Combine(FileSystem.CacheDirectory, "sharing-root", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string attachment = Path.Combine(directory, AttachmentName);
        await File.WriteAllTextAsync(attachment, diagnostics);
        var message = new EmailMessage(Subject, "", recipient)
        {
            Attachments = [new EmailAttachment(attachment, "text/plain")]
        };

#if WINDOWS
        try
        {
            await Email.Default.ComposeAsync(message);
        }
        catch (Exception)
        {
            // Some portable Windows installations have a mail app without a MAPI handler.
            string draft = Path.Combine(directory, "VocaLens-feedback.eml");
            string boundary = Guid.NewGuid().ToString("N");
            string base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(diagnostics),
                Base64FormattingOptions.InsertLineBreaks);
            string content = string.Join("\r\n",
                "X-Unsent: 1", $"To: {recipient}", $"Subject: {Subject}", "MIME-Version: 1.0",
                $"Content-Type: multipart/mixed; boundary=\"{boundary}\"", "",
                $"--{boundary}", "Content-Type: text/plain; charset=utf-8", "", "",
                $"--{boundary}", $"Content-Type: text/plain; name=\"{AttachmentName}\"",
                $"Content-Disposition: attachment; filename=\"{AttachmentName}\"",
                "Content-Transfer-Encoding: base64", "", base64, $"--{boundary}--", "");
            await File.WriteAllTextAsync(draft, content);
            if (!await Launcher.Default.OpenAsync(new OpenFileRequest(Subject, new ReadOnlyFile(draft))))
                throw new InvalidOperationException("No email client was available to open the draft.");
        }
#else
        if (!Email.Default.IsComposeSupported)
            throw new FeatureNotSupportedException("No email client is available.");
        await Email.Default.ComposeAsync(message);
#endif
    }
}
