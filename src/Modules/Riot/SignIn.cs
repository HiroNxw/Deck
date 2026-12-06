// Deck / Riot - fills the Riot Client's sign-in form through Windows UI Automation (the interface
// screen readers use) and presses its sign-in button.
//
// No keystrokes are simulated: the text is set on the username and password boxes directly, so
// nothing can land in another window if the focus moves. The form's controls are found by the ids
// the client gives them: "username", "password" and "remember-me".
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Automation;

namespace Deck
{
    // The sign-in form found in a Riot Client window.
    class SignInForm
    {
        public IntPtr Window;
        public AutomationElement Root, Username, Password;
    }

    static class SignIn
    {
        const string UsernameId = "username";
        const string PasswordId = "password";
        const string RememberId = "remember-me";
        const string SubmitClass = "icon-button";   // the sign-in arrow has no name or id, only this class

        static AutomationElement ById(AutomationElement root, string id)
        {
            try { return root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id)); }
            catch { return null; }
        }

        static AutomationElement SubmitButton(AutomationElement root)
        {
            try
            {
                foreach (AutomationElement button in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                {
                    string classes = button.Current.ClassName ?? "";
                    if (Array.IndexOf(classes.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), SubmitClass) >= 0) return button;
                }
            }
            catch { }
            return null;
        }

        // The sign-in form in window, or null when that window isn't showing it.
        public static SignInForm Find(IntPtr window)
        {
            try
            {
                // A minimized Chromium window exposes no page content.
                if (Native.IsIconic(window)) Native.ShowWindow(window, Native.SW_RESTORE);
                AutomationElement root = AutomationElement.FromHandle(window);
                AutomationElement username = ById(root, UsernameId), password = ById(root, PasswordId);
                if (username == null || password == null) return null;
                // Only a masked password box counts: never put a password in a visible field.
                if (!password.Current.IsPassword) return null;
                SignInForm form = new SignInForm();
                form.Window = window; form.Root = root; form.Username = username; form.Password = password;
                return form;
            }
            catch { return null; }
        }

        // Polls windows() until one shows the sign-in form or the time is up (then null).
        // sawWindow says whether a client window was seen at all.
        public static SignInForm WaitForForm(Func<List<IntPtr>> windows, int timeoutMs, out bool sawWindow)
        {
            sawWindow = false;
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (true)
            {
                foreach (IntPtr w in windows())
                {
                    sawWindow = true;
                    SignInForm form = Find(w);
                    if (form != null) return form;
                }
                if (DateTime.UtcNow >= deadline) return null;
                Thread.Sleep(300);
            }
        }

        // The form once the page has stopped changing: the same boxes found twice in a row, 300 ms
        // apart (the page can re-render just after it first appears). Null if the form went away.
        public static SignInForm Settle(SignInForm first)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            SignInForm last = first;
            while (true)
            {
                Thread.Sleep(300);
                SignInForm now = Find(last.Window);
                if (now == null) return null;
                bool same;
                try { same = Automation.Compare(now.Username, last.Username) && Automation.Compare(now.Password, last.Password); }
                catch { same = false; }
                if (same || DateTime.UtcNow >= deadline) return now;
                last = now;
            }
        }

        // Puts the username and password in the form, unticks "Stay signed in" and presses the
        // sign-in button. Returns once the button is pressed; what follows (captcha, 2FA code) is
        // for the user to do.
        public static void FillAndSubmit(SignInForm form, string username, string password)
        {
            string lost = L.T("L'écran de connexion Riot a changé pendant le remplissage. Réessaie.");
            ValuePattern userBox, passBox;
            try
            {
                userBox = (ValuePattern)form.Username.GetCurrentPattern(ValuePattern.Pattern);
                passBox = (ValuePattern)form.Password.GetCurrentPattern(ValuePattern.Pattern);
                userBox.SetValue(username);
                passBox.SetValue(password);
            }
            catch (Exception) { throw new SwitchException(lost); }

            // Read back: the username exactly, the password by length only. The client applies the
            // values a moment later, so give it time.
            DateTime deadline = DateTime.UtcNow.AddSeconds(3);
            while (true)
            {
                bool taken;
                try { taken = userBox.Current.Value == username && (passBox.Current.Value ?? "").Length == password.Length; }
                catch (Exception) { throw new SwitchException(lost); }
                if (taken) break;
                if (DateTime.UtcNow >= deadline) throw new SwitchException(L.T("Le Riot Client n'a pas accepté les identifiants. Réessaie."));
                Thread.Sleep(100);
            }

            // With "Stay signed in" ticked the next launch skips this screen, which would stop the next switch.
            try
            {
                AutomationElement remember = ById(form.Root, RememberId);
                object toggle;
                if (remember != null && remember.TryGetCurrentPattern(TogglePattern.Pattern, out toggle) && ((TogglePattern)toggle).Current.ToggleState == ToggleState.On)
                    ((TogglePattern)toggle).Toggle();
            }
            catch { }

            // The button enables once the client has taken the input.
            deadline = DateTime.UtcNow.AddSeconds(5);
            while (true)
            {
                AutomationElement button = SubmitButton(form.Root);
                bool enabled = false;
                try { enabled = button != null && button.Current.IsEnabled; } catch { }
                if (enabled)
                {
                    try { ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); }
                    catch (Exception) { throw new SwitchException(lost); }
                    Native.SetForegroundWindow(form.Window);
                    return;
                }
                if (DateTime.UtcNow >= deadline)
                {
                    Native.SetForegroundWindow(form.Window);
                    throw new SwitchException(L.T("Les identifiants sont remplis, mais le bouton de connexion n'a pas réagi. Appuie sur Entrée dans le Riot Client."));
                }
                Thread.Sleep(100);
            }
        }

        // What Deck can see of the Riot Client right now, in words. Changes nothing (except
        // restoring a minimized client window) and never reads what is in the boxes.
        public static string Describe()
        {
            string exe = RiotInstall.ClientPath();
            if (exe == null) return L.T("Riot Client : introuvable. Est-il installé ?");
            string text = L.T("Riot Client : ") + exe + "\n";

            List<RunningProcess> ui = Processes.Find(RiotInstall.ClientUiExes, System.IO.Path.GetDirectoryName(exe));
            List<IntPtr> windows = Processes.WindowsOf(ui);
            Processes.DisposeAll(ui);
            if (windows.Count == 0) return text + L.T("Fenêtre du client : aucune. Ouvre le Riot Client sur son écran de connexion et relance la vérification.");

            foreach (IntPtr w in windows)
            {
                SignInForm form = Find(w);
                if (form == null) continue;
                string remember = L.T("introuvable"), submit = L.T("introuvable");
                try
                {
                    AutomationElement box = ById(form.Root, RememberId);
                    object toggle;
                    if (box != null && box.TryGetCurrentPattern(TogglePattern.Pattern, out toggle)) remember = ((TogglePattern)toggle).Current.ToggleState == ToggleState.On ? L.T("coché") : L.T("non coché");
                    AutomationElement button = SubmitButton(form.Root);
                    if (button != null) submit = button.Current.IsEnabled ? L.T("trouvé, actif") : L.T("trouvé, inactif tant que les champs sont vides");
                }
                catch { }
                return text + L.T("Fenêtre du client : ouverte\nChamp nom d'utilisateur : trouvé\nChamp mot de passe : trouvé, masqué\n« Rester connecté » : ") + remember + L.T("\nBouton de connexion : ") + submit
                    + L.T("\n\nDeck peut remplir cet écran de connexion.");
            }
            return text + L.T("Fenêtre du client : ouverte, mais sans formulaire de connexion.\nSi tu es connecté, déconnecte-toi d'abord dans le client. Si l'écran de connexion est affiché, Riot l'a modifié et Deck ne peut pas le remplir.");
        }
    }
}
