namespace AutoServe.Components.Pages.Auth;

public partial class Login
{
    private string username = "";
    private string password = "";
    private bool rememberMe;
    private bool isLoading;
    private bool showPassword;
    private string errorMessage = "";

    private void TogglePassword() => showPassword = !showPassword;

    private async Task HandleLoginAsync()
    {
        isLoading = true;
        errorMessage = "";

        try
        {
            var (success, error) = await Controller.LoginAsync(username, password);
            if (!success)
            {
                errorMessage = error ?? "Unable to sign in right now. Please try again.";
                return;
            }

            Navigation.NavigateTo("/");
        }
        finally
        {
            isLoading = false;
        }
    }
}
