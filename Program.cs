using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System;  // <- ЭТА СТРОКА БЫЛА ПРОПУЩЕНА (нужна для DateTime)

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Получаем порт из переменной окружения (для облачного хостинга)
var port = Environment.GetEnvironmentVariable("PORT") ?? "5000";
app.Urls.Add($"http://0.0.0.0:{port}");
app.Urls.Add($"http://localhost:{port}");

// ========== ХРАНИЛИЩА ДАННЫХ ==========
var polls = new List<Poll>();
var users = new List<User>();
var nextPollId = 1;
var nextOptionId = 1;
var nextUserId = 2;

// Создаём администратора по умолчанию
users.Add(new User
{
    Id = 1,
    Username = "admin",
    Email = "admin@voicehub.com",
    Password = "admin123",
    IsAdmin = true,
    VotedPolls = new List<int>(),
    RegDate = DateTime.Now
});

// Тестовые опросы
polls.Add(new Poll
{
    Id = nextPollId++,
    Title = "Лучший язык программирования 2024",
    Description = "Какой язык вы считаете самым удобным?",
    Options = new List<VoteOption>
    {
        new() { Id = nextOptionId++, Text = "C#", Votes = 15 },
        new() { Id = nextOptionId++, Text = "Python", Votes = 12 },
        new() { Id = nextOptionId++, Text = "JavaScript", Votes = 8 }
    },
    VotedUsers = new List<int>(),
    AuthorId = 1,
    IsActive = true
});

polls.Add(new Poll
{
    Id = nextPollId++,
    Title = "Какой браузер лучше?",
    Description = "Ваш основной браузер",
    Options = new List<VoteOption>
    {
        new() { Id = nextOptionId++, Text = "Chrome", Votes = 25 },
        new() { Id = nextOptionId++, Text = "Firefox", Votes = 10 },
        new() { Id = nextOptionId++, Text = "Edge", Votes = 5 }
    },
    VotedUsers = new List<int>(),
    AuthorId = 1,
    IsActive = true
});

// ========== API ENDPOINTS ==========

// Получить все активные опросы
app.MapGet("/api/polls", () => polls.Where(p => p.IsActive).ToList());

// Получить конкретный опрос
app.MapGet("/api/polls/{id}", (int id) =>
{
    var poll = polls.FirstOrDefault(p => p.Id == id);
    return poll != null ? Results.Ok(poll) : Results.NotFound();
});

// Получить всех пользователей (только для админа, но без проверки на клиенте)
app.MapGet("/api/users", () => users);

// Регистрация
app.MapPost("/api/register", async (HttpContext context) =>
{
    var request = await JsonSerializer.DeserializeAsync<RegisterRequest>(context.Request.Body);
    if (request == null || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        return Results.BadRequest(new { error = "Заполните все поля" });

    if (users.Any(u => u.Username == request.Username))
        return Results.BadRequest(new { error = "Логин уже занят" });

    var newUser = new User
    {
        Id = nextUserId++,
        Username = request.Username,
        Email = request.Email ?? "",
        Password = request.Password,
        IsAdmin = false,
        VotedPolls = new List<int>(),
        RegDate = DateTime.Now
    };
    users.Add(newUser);
    return Results.Ok(new { message = "Регистрация успешна", userId = newUser.Id });
});

// Вход
app.MapPost("/api/login", async (HttpContext context) =>
{
    var request = await JsonSerializer.DeserializeAsync<LoginRequest>(context.Request.Body);
    if (request == null) return Results.BadRequest();

    var user = users.FirstOrDefault(u => u.Username == request.Username && u.Password == request.Password && !u.IsAdmin);
    if (user == null) return Results.NotFound(new { error = "Неверный логин или пароль" });

    return Results.Ok(new { id = user.Id, username = user.Username, email = user.Email, regDate = user.RegDate, votedPolls = user.VotedPolls });
});

// Вход администратора
app.MapPost("/api/admin/login", async (HttpContext context) =>
{
    var request = await JsonSerializer.DeserializeAsync<LoginRequest>(context.Request.Body);
    if (request == null) return Results.BadRequest();

    var admin = users.FirstOrDefault(u => u.Username == request.Username && u.Password == request.Password && u.IsAdmin);
    if (admin == null) return Results.NotFound(new { error = "Неверные данные администратора" });

    return Results.Ok(new { id = admin.Id, username = admin.Username, email = admin.Email, regDate = admin.RegDate, votedPolls = admin.VotedPolls, isAdmin = true });
});

// Создание опроса
app.MapPost("/api/polls", async (HttpContext context) =>
{
    var request = await JsonSerializer.DeserializeAsync<CreatePollRequest>(context.Request.Body);
    if (request == null || string.IsNullOrWhiteSpace(request.Title) || request.Options == null || request.Options.Count < 2)
        return Results.BadRequest(new { error = "Название обязательно и минимум 2 варианта" });

    var authorId = request.AuthorId;
    if (authorId == 0) return Results.BadRequest(new { error = "Автор не указан" });

    var newPoll = new Poll
    {
        Id = nextPollId++,
        Title = request.Title,
        Description = request.Description ?? "",
        Options = new List<VoteOption>(),
        VotedUsers = new List<int>(),
        AuthorId = authorId,
        IsActive = true
    };

    foreach (var opt in request.Options)
    {
        newPoll.Options.Add(new VoteOption { Id = nextOptionId++, Text = opt.Text, Votes = 0 });
    }

    polls.Add(newPoll);
    return Results.Ok(new { message = "Опрос создан", pollId = newPoll.Id });
});

// Удаление опроса
app.MapDelete("/api/polls/{id}", (int id) =>
{
    var poll = polls.FirstOrDefault(p => p.Id == id);
    if (poll == null) return Results.NotFound(new { error = "Опрос не найден" });
    polls.Remove(poll);
    return Results.Ok(new { message = "Опрос удалён" });
});

// Голосование
app.MapPost("/api/polls/{id}/vote", async (int id, HttpContext context) =>
{
    var request = await JsonSerializer.DeserializeAsync<VoteRequest>(context.Request.Body);
    if (request == null) return Results.BadRequest();

    var poll = polls.FirstOrDefault(p => p.Id == id);
    if (poll == null) return Results.NotFound(new { error = "Опрос не найден" });

    var user = users.FirstOrDefault(u => u.Id == request.UserId);
    if (user == null) return Results.BadRequest(new { error = "Пользователь не найден" });

    if (user.VotedPolls.Contains(id))
        return Results.BadRequest(new { error = "Вы уже голосовали" });

    var option = poll.Options.FirstOrDefault(o => o.Id == request.OptionId);
    if (option == null) return Results.BadRequest(new { error = "Вариант не найден" });

    option.Votes++;
    user.VotedPolls.Add(id);
    poll.VotedUsers.Add(request.UserId);

    return Results.Ok(new { message = "Голос принят" });
});

// Удаление пользователя (админ)
app.MapDelete("/api/admin/users/{userId}", (int userId) =>
{
    var user = users.FirstOrDefault(u => u.Id == userId);
    if (user == null) return Results.NotFound(new { error = "Пользователь не найден" });
    if (user.IsAdmin) return Results.BadRequest(new { error = "Нельзя удалить администратора" });

    users.Remove(user);

    // Удаляем голоса пользователя из опросов
    foreach (var poll in polls)
    {
        poll.VotedUsers.Remove(userId);
    }

    return Results.Ok(new { message = "Пользователь удалён" });
});

// ========== СТАТИЧЕСКИЕ ФАЙЛЫ ==========
app.UseDefaultFiles();
app.UseStaticFiles();

app.Run();

// ========== МОДЕЛИ ДАННЫХ ==========
public class Poll
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public List<VoteOption> Options { get; set; } = new();
    public List<int> VotedUsers { get; set; } = new();
    public int AuthorId { get; set; }
}

public class VoteOption
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public int Votes { get; set; }
}

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public bool IsAdmin { get; set; }
    public List<int> VotedPolls { get; set; } = new();
    public DateTime RegDate { get; set; }
}

// ========== REQUEST МОДЕЛИ ==========
public class VoteRequest
{
    public int UserId { get; set; }
    public int OptionId { get; set; }
}

public class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public class RegisterRequest
{
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class CreatePollRequest
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public List<VoteOption> Options { get; set; } = new();
    public int AuthorId { get; set; }
}