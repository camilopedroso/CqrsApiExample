namespace CqrsApiExample.Contracts.User;

public record ChangeUserNameRequest(string Name,
                                    string Surname);
