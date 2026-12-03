using Journey.Data;

namespace Journey.Api.Endpoints;

/// <summary>Errors shown to users say what happened (title) and what to do next (detail).</summary>
public static class UserErrors
{
    public static IResult Problem(string whatHappened, string whatToDo, int status = StatusCodes.Status400BadRequest) =>
        Results.Problem(title: whatHappened, detail: whatToDo, statusCode: status);

    public static IResult From(LibraryException ex) =>
        Problem(ex.Message, ex.WhatToDo ?? "Try again. If it keeps happening, restart the app.");
}
