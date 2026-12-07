// Deck - "what's new": the changes of each version, shown once after an update and on request
// from Settings. Add a section at the top of All() with every release.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Deck
{
    static class WhatsNew
    {
        public class Section
        {
            public string Version;
            public List<string> Lines = new List<string>();
        }

        // Newest first.
        public static List<Section> All()
        {
            List<Section> all = new List<Section>();

            Section s = new Section();
            s.Version = "1.3.9";
            s.Lines.Add(L.T("Notifications : un symbole coloré dit tout de suite de quoi il s'agit, plante pour la drogue, dollar pour la taxe, éprouvette pour le réacteur, flocon pour le congélateur, réveil pour les autres minuteurs. La barre de temps prend la même couleur."));
            s.Lines.Add(L.T("Le même symbole apparaît sur les cartes des minuteurs, dans la liste et dans le compte à rebours flottant."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.8";
            s.Lines.Add(L.T("Labo : temps revérifiés sur plusieurs sites. Les réacteurs ne changent pas ; le congélateur avec plusieurs améliorations sonne un peu plus tard, pour ne jamais sonner avant la fin."));
            s.Lines.Add(L.T("Page ROB RUN : le bonus de 20 % est celui d'un laboratoire de la carte à côté de ta base, il est donc désactivé au départ."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.7";
            s.Lines.Add(L.T("Minuteurs ROB RUN : la durée vient des améliorations choisies, elle ne se saisit plus à la main."));
            s.Lines.Add(L.T("Page ROB RUN, plantes : tu choisis les améliorations des tables et la durée de pousse suit ; les sacs sont comptés à 3 par plante, la moyenne."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.6";
            s.Lines.Add(L.T("Nouvelle page ROB RUN : des calculateurs pour les plantes, le labo et les colonies. Tu indiques ce que tu as, Deck donne ce que ça rapporte par heure et d'ici le wipe."));
            s.Lines.Add(L.T("Colonies de niveau 1, 2 et 3 : prix, temps pour rentabiliser un achat et gain au wipe, avec la courbe dépense contre gains."));
            s.Lines.Add(L.T("Compte à rebours du wipe à partir de l'âge du serveur. Au wipe, tous les minuteurs s'arrêtent."));
            s.Lines.Add(L.T("Un minuteur peut compter pour plusieurs (trois tables de culture : affiché ×3)."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.5";
            s.Lines.Add(L.T("La fenêtre revient là où tu l'avais laissée (écran, place et taille), même après un redémarrage."));
            s.Lines.Add(L.T("Minuteurs en grand : l'heure de fin sur chaque carte, et « Clique pour relancer » quand c'est prêt."));
            s.Lines.Add(L.T("Un point jaune à côté de Minuteurs dans le menu quand un minuteur est prêt."));
            s.Lines.Add(L.T("Laisse la souris sur une icône pour voir ce qu'elle fait ; les notifications apparaissent et s'effacent en fondu."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.4";
            s.Lines.Add(L.T("Notifications Deck : une barre montre le temps restant avant qu'elles disparaissent, et un bouton Ignorer les ferme tout de suite."));
            s.Lines.Add(L.T("Minuteurs : la notification reste 10 secondes, durée réglable dans les paramètres."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.3";
            s.Lines.Add(L.T("Minuteurs en grand : le bouton Ajouter propose aussi les minuteurs ROB RUN tout prêts, et les cartes prennent toute la largeur."));
            s.Lines.Add(L.T("Un bouton Réglages sur les pages Réseau, Comptes Riot, Minuteurs et Audio ouvre directement leurs réglages."));
            s.Lines.Add(L.T("Serveurs League of Legends en un clic pour le ping de jeu ; un minuteur sans nom prend sa durée comme nom."));
            s.Lines.Add(L.T("Comptes Riot : Deck demande maintenant avant de fermer un jeu en cours (réglable)."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.2";
            s.Lines.Add(L.T("Minuteurs en grand : une carte par minuteur qui remplit la fenêtre, lisible de loin ou sur un second écran. Bouton Grand / Liste en haut à droite."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.1";
            s.Lines.Add(L.T("ROB RUN : minuteurs du labo, réacteur chimique (selon son niveau) et congélateur (selon ses améliorations)."));
            s.Lines.Add(L.T("La page Minuteurs défile quand il y a beaucoup de minuteurs."));
            all.Add(s);

            s = new Section();
            s.Version = "1.3.0";
            s.Lines.Add(L.T("Cette fenêtre : les nouveautés s'affichent une fois après chaque mise à jour."));
            s.Lines.Add(L.T("Barre de progression pendant l'installation et le téléchargement d'une mise à jour."));
            s.Lines.Add(L.T("Sauvegarde automatique des réglages à chaque lancement, avec restauration depuis Paramètres."));
            all.Add(s);

            s = new Section();
            s.Version = "1.2.0";
            s.Lines.Add(L.T("Minuteurs : raccourci pour relancer, notification avec boutons, mention Discord, compte à rebours flottant."));
            s.Lines.Add(L.T("Comptes Riot : note et raccourci par compte, ordre libre, code de verrouillage, comptes sans mot de passe."));
            s.Lines.Add(L.T("Réseau : ping d'un serveur de jeu et origine des pics de lag."));
            s.Lines.Add(L.T("Nouveaux modules : Audio, Jeux et Système."));
            s.Lines.Add(L.T("Français ou anglais, affichage net sur chaque écran, export et import des réglages."));
            all.Add(s);
            return all;
        }

        // The sections to show to someone who last saw version seen: the newer ones. With no
        // known version ("" for an update from before this existed), the newest one. null: all.
        public static List<Section> Since(string seen)
        {
            List<Section> all = All(), newer = new List<Section>();
            if (seen == null) return all;
            foreach (Section s in all)
            {
                if (seen.Length > 0 && Updater.IsNewer(s.Version, seen)) newer.Add(s);
            }
            if (seen.Length == 0 && all.Count > 0) newer.Add(all[0]);
            return newer;
        }

        public static void Show(Form owner, string seen)
        {
            List<Section> sections = Since(seen);
            if (sections.Count == 0) return;
            using (WhatsNewDialog dialog = new WhatsNewDialog(sections)) dialog.ShowOver(owner);
        }
    }

    class WhatsNewDialog : DialogForm
    {
        public WhatsNewDialog(List<WhatsNew.Section> sections) : base(L.T("Nouveautés"))
        {
            int m = Theme.Px(22), width = Theme.Px(500), inner = width - 2 * m, indent = Theme.Px(16);
            int y = m;
            foreach (WhatsNew.Section section in sections)
            {
                Txt head = new Txt("Deck " + section.Version, Theme.BodyBold, Tone.Normal);
                head.Location = new Point(m, y);
                Controls.Add(head);
                y = head.Bottom + Theme.Px(8);
                foreach (string line in section.Lines)
                {
                    Txt dot = new Txt("•", Theme.Body, Tone.Dim);
                    dot.Location = new Point(m, y);
                    Controls.Add(dot);
                    Para text = Paragraph(line, m + indent, y, inner - indent, Tone.Dim);
                    y = text.Bottom + Theme.Px(6);
                }
                y += Theme.Px(10);
            }
            y += Theme.Px(4);
            Btn close = new Btn(L.T("Fermer"), BtnKind.Primary);
            close.Width = Math.Max(close.PreferredWidth(), Theme.Px(92));
            close.Location = new Point(width - m - close.Width, y);
            close.DialogResult = DialogResult.OK;
            Controls.Add(close);
            AcceptButton = close;
            CancelButton = close;
            ClientSize = new Size(width, y + close.Height + m);
        }
    }
}
