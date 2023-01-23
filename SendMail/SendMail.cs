using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Newtonsoft.Json;

namespace SendMail
{
    class TestConfiguration
    {
        public class EmailInfo
        {
            public string RealName { get; set; }
            public string EmailAddress { get; set; }

            public EmailInfo()
            {
                RealName = "";
                EmailAddress = "";
            }
        }

        public EmailInfo EmailSender { get; set; }
        public string EmailSubject { get; set; }
        public string SenderPassword { get; set; }
        public List<EmailInfo> EmailDestinations { get; set; }
        public string EmailHost { get; set; }
        public int EmailPort { get; set; }

        public string ResultsFile { get; set; }
        public string GitInfo { get; set; }

        TestConfiguration()
        {
            EmailSender = new();
            EmailDestinations = new List<EmailInfo>();
            SenderPassword = "";
            EmailSubject = "";
            EmailHost = "";
            ResultsFile = "";
            GitInfo = "";
        }

    }

    class Program
    {
        static DateTime Date;
        static public TestConfiguration? TestConfiguration { get; set; }


        static void Main(string[] args)
        {
            if (args.Length != 1)
            {
                Console.Write("Must have one parameter, the path for the configuration file.");
            }
            Date = DateTime.Now.Date;
            string config = File.ReadAllText(args[0]);
            TestConfiguration = JsonConvert.DeserializeObject<TestConfiguration>(config);
            if (TestConfiguration != null)
            {
                string resultsText = File.ReadAllText(TestConfiguration.ResultsFile);
                string htmlText = GenerateReport(resultsText);
                SendMail(htmlText);
            }
        }

        public static void SendMail(string htmlText)
        {
            if (TestConfiguration == null)
            {
                return;
            }

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(TestConfiguration.EmailSender.RealName, TestConfiguration.EmailSender.EmailAddress));
            foreach (var dest in TestConfiguration.EmailDestinations)
            {
                message.To.Add(new MailboxAddress(dest.RealName, dest.EmailAddress));
            }

            message.Subject = TestConfiguration.EmailSubject;

            message.Body = new TextPart("html")
            {
                Text = htmlText
            };

            // For debugging email issues, replace the next line with: 
            // using (var client = new SmtpClient(new ProtocolLogger("smtp.log")))
            using (var client = new SmtpClient())
            {
                client.Connect(TestConfiguration.EmailHost, TestConfiguration.EmailPort, SecureSocketOptions.SslOnConnect);

                client.Authenticate(TestConfiguration.EmailSender.EmailAddress, TestConfiguration.SenderPassword);

                client.Send(message);
                client.Disconnect(true);
            }

        }

        public static string GenerateReport(string resultsText)
        {
            string report = $"Results of the automated Scripture Forge tests run on {Date.ToString("D")}.<br>";
            report += "<br><b>Summary:</b><br>";
            var rx = new Regex(@"Passed:\s+([0-9]+)");
            var match = rx.Match(resultsText);
            if (match.Success)
            {
                report += $"{match.Value}<br>";
            }
            else
            {
                report += "Passed: (cannot parse) <br>";
            }
            rx = new Regex(@"Failed:\s+([0-9]+)");
            match = rx.Match(resultsText);
            if (match.Success)
            {
                report += $"{match.Value}<br>";
            }
            else
            {
                report += "Failures: (cannot parse) <br>";
            }

            rx = new Regex(@"Skipped:\s+([0-9]+)");
            match = rx.Match(resultsText);
            if (match.Success)
            {
                report += $"{match.Value}<br>";
            }
            else
            {
                report += "Skipped: (cannot parse) <br>";
            }

            rx = new Regex(@"Total:\s+([0-9]+)");
            match = rx.Match(resultsText);
            if (match.Success)
            {
                report += $"{match.Value}<br>";
            }
            else
            {
                report += "Total: (cannot parse) <br>";
            }

            report += $"<br><b>Details:</b><br><pre>{resultsText}</pre>";

            return report;
        }

    }
}