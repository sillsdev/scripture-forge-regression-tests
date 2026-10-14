namespace SFTests
{
    /// <summary>
    /// This class holds xpaths for items on the Projects page.
    /// </summary>
    public static class ProjectsPage
    {
        public const string UrlSuffix = "/projects";
        public static string Page = "//app-my-projects";
        // Shown until SF has loaded the user's connected projects:
        public static string LoadingCard = "//mat-card[@id='sf-loading-card']";
        
        public static string ConnectProjectButton = $"//div[@data-pt-project-id='{SFTests.ProjectGuid}']//span[contains(text(),'Connect')]";
        public static string ConnectOtherProjectButtonByGuid(string guid) => $"//div[@data-pt-project-id='{guid}']//span[contains(text(),'Connect')]";
        public static string ConnectOtherProjectButtonByName(string name) => $"//span[contains(text(),'{name}')]//ancestor::div[contains(@class,'user-unconnected-project')]//span[contains(text(),'Connect')]";
        public static string Projects = "//mat-card";
        public static string OpenProjectButton(int n) => $"//mat-card[{n}]";
        public static string OpenProjectName(int n) => OpenProjectButton(n) + "//span[contains(@class,'project-name')]";
        public static string ActiveProjectButton = "//mat-card[contains(@class,'active-project')]";
        public static string ActiveProjectName = ActiveProjectButton + "//span[contains(@class,'project-name')]";
        public static string ConnectedProjects = "//mat-card[contains(@class,'user-connected-project')]";
        public static string DblResources = "//mat-card[contains(@class,'user-connected-resource')]";

        public static string ProjectName(string name) => $"//span[contains(text(), '{name}')]";
        public static string ProjectShortName(string name) => $"//b[contains(text(), '{name}')]";

        public static int GetConnectedProjectNumber(User user, string projectName)
        {
            // Get the number to use to open one of the already connected projects.
            int count = user.GetsCountOf(ProjectsPage.ConnectedProjects);
            for (int i = 1; i <= count; i++)
            {
                string theConnectedProjectName = user.GetsTextOf(ProjectsPage.OpenProjectName(i));
                if (theConnectedProjectName.Contains(projectName))
                {
                    return i;
                }
            }
            return 0;
        }

        public static bool OpenProject(User user, string projectName)
        {
            int count = user.GetsCountOf(ProjectsPage.Projects);
            for (int i = 1; i <= count; i++)
            {
                string theConnectedProjectName = user.GetsTextOf(ProjectsPage.OpenProjectName(i));
                if (theConnectedProjectName.Contains(projectName))
                {
                    user.ClicksOn(OpenProjectButton(i));
                    return true;
                }
            }
            return false;
        }
    }
}