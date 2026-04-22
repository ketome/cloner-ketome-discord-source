using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace DiscordServerCopier
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(@"
██╗  ██╗███████╗████████╗ ██████╗ ███╗   ███╗███████╗
██║ ██╔╝██╔════╝╚══██╔══╝██╔═══██╗████╗ ████║██╔════╝
█████╔╝ █████╗     ██║   ██║   ██║██╔████╔██║█████╗  
██╔═██╗ ██╔══╝     ██║   ██║   ██║██║╚██╔╝██║██╔══╝  
██║  ██╗███████╗   ██║   ╚██████╔╝██║ ╚═╝ ██║███████╗
╚═╝  ╚═╝╚══════╝   ╚═╝    ╚═════╝ ╚═╝     ╚═╝╚══════╝");
            Console.ResetColor();

            Console.Write("\n[?] Enter user token: ");
            string token = Console.ReadLine()?.Trim() ?? "";

            Console.Write("[?] Enter source server ID: ");
            string sourceGuildId = Console.ReadLine()?.Trim() ?? "";

            Console.Write("[?] Enter target server ID: ");
            string targetGuildId = Console.ReadLine()?.Trim() ?? "";

            var copier = new ServerCopier(token);

            try
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("\n[*] Fetching source server information...");
                Console.ResetColor();

                await copier.CopyServer(sourceGuildId, targetGuildId);

                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("\n[✓] Server copied successfully!");
                Console.ResetColor();
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n[✗] Error: {ex.Message}");
                Console.ResetColor();
            }

            Console.WriteLine("\nPress any key to exit...");
            Console.ReadKey();
        }
    }

    public class ServerCopier
    {
        private readonly HttpClient _client;
        private const string BaseUrl = "https://discord.com/api/v10";

        public ServerCopier(string token)
        {
            _client = new HttpClient();

            // Set Authorization header directly without validation
            _client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", token);
            _client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
        }

        public async Task CopyServer(string sourceId, string targetId)
        {
            // 1. Fetch roles
            Console.WriteLine("[*] Fetching roles...");
            var roles = await GetRoles(sourceId);
            Console.WriteLine($"    ✓ Found {roles.Count} roles");

            // 2. Fetch channels and categories
            Console.WriteLine("[*] Fetching channels and categories...");
            var channels = await GetChannels(sourceId);
            var categories = channels.Where(c => c.Type == 4).ToList();
            var textChannels = channels.Where(c => c.Type == 0).ToList();
            var voiceChannels = channels.Where(c => c.Type == 2).ToList();
            Console.WriteLine($"    ✓ {categories.Count} categories | {textChannels.Count} text channels | {voiceChannels.Count} voice channels");

            // 3. Optionally delete existing channels on target server
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.Write("\n[!] Delete existing channels on the target server first? (y/n): ");
            Console.ResetColor();
            string? choice = Console.ReadLine();

            if (choice?.ToLower() == "y")
            {
                Console.WriteLine("[*] Deleting old channels...");
                var targetChannels = await GetChannels(targetId);
                foreach (var ch in targetChannels)
                {
                    await DeleteChannel(ch.Id);
                    await Task.Delay(300);
                    Console.Write(".");
                }
                Console.WriteLine();
            }

            // 4. Create roles
            Console.WriteLine("\n[*] Creating roles...");
            var roleIdMap = new Dictionary<string, string>();

            foreach (var role in roles.Where(r => r.Name != "@everyone").OrderBy(r => r.Position))
            {
                try
                {
                    var newRole = await CreateRole(targetId, role);
                    if (newRole != null)
                    {
                        roleIdMap[role.Id] = newRole.Id;
                        Console.WriteLine($"    ✓ Role: {role.Name}");
                    }
                    await Task.Delay(500);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"    ✗ Failed to create role {role.Name}: {ex.Message}");
                }
            }

            // 5. Create categories
            Console.WriteLine("\n[*] Creating categories...");
            var categoryIdMap = new Dictionary<string, string>();

            foreach (var cat in categories.OrderBy(c => c.Position))
            {
                try
                {
                    var newCat = await CreateChannel(targetId, cat, null);
                    if (newCat != null)
                    {
                        categoryIdMap[cat.Id] = newCat.Id;
                        Console.WriteLine($"    ✓ Category: {cat.Name}");
                    }
                    await Task.Delay(500);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"    ✗ Failed to create category {cat.Name}: {ex.Message}");
                }
            }

            // 6. Create text channels
            Console.WriteLine("\n[*] Creating text channels...");
            foreach (var ch in textChannels.OrderBy(c => c.Position))
            {
                try
                {
                    string? parentId = ch.ParentId != null && categoryIdMap.ContainsKey(ch.ParentId)
                        ? categoryIdMap[ch.ParentId] : null;

                    var newCh = await CreateChannel(targetId, ch, parentId);
                    if (newCh != null)
                        Console.WriteLine($"    ✓ #{ch.Name}");

                    await Task.Delay(500);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"    ✗ Failed to create text channel #{ch.Name}: {ex.Message}");
                }
            }

            // 7. Create voice channels
            Console.WriteLine("\n[*] Creating voice channels...");
            foreach (var ch in voiceChannels.OrderBy(c => c.Position))
            {
                try
                {
                    string? parentId = ch.ParentId != null && categoryIdMap.ContainsKey(ch.ParentId)
                        ? categoryIdMap[ch.ParentId] : null;

                    var newCh = await CreateChannel(targetId, ch, parentId);
                    if (newCh != null)
                        Console.WriteLine($"    ✓ 🔊 {ch.Name}");

                    await Task.Delay(500);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"    ✗ Failed to create voice channel {ch.Name}: {ex.Message}");
                }
            }

            // 8. Copy emojis
            Console.Write("\n[!] Do you want to copy custom emojis? (y/n): ");
            choice = Console.ReadLine();
            if (choice?.ToLower() == "y")
            {
                Console.WriteLine("[*] Copying emojis...");
                await CopyEmojis(sourceId, targetId);
            }

            Console.WriteLine($"\n[✓] Summary:\n    - Roles: {roleIdMap.Count}\n    - Categories: {categoryIdMap.Count}\n    - Text channels: {textChannels.Count}\n    - Voice channels: {voiceChannels.Count}");
        }

        private async Task<List<DiscordRole>> GetRoles(string guildId)
        {
            var response = await _client.GetAsync($"{BaseUrl}/guilds/{guildId}");
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);
            var roles = new List<DiscordRole>();

            foreach (var role in doc.RootElement.GetProperty("roles").EnumerateArray())
            {
                roles.Add(new DiscordRole
                {
                    Id = role.GetProperty("id").GetString() ?? "",
                    Name = role.GetProperty("name").GetString() ?? "",
                    Color = role.GetProperty("color").GetInt32(),
                    Hoist = role.GetProperty("hoist").GetBoolean(),
                    Permissions = role.GetProperty("permissions").GetString() ?? "0",
                    Mentionable = role.GetProperty("mentionable").GetBoolean(),
                    Position = role.GetProperty("position").GetInt32()
                });
            }
            return roles;
        }

        private async Task<List<DiscordChannel>> GetChannels(string guildId)
        {
            var response = await _client.GetAsync($"{BaseUrl}/guilds/{guildId}/channels");
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);
            var channels = new List<DiscordChannel>();

            foreach (var ch in doc.RootElement.EnumerateArray())
            {
                channels.Add(new DiscordChannel
                {
                    Id = ch.GetProperty("id").GetString() ?? "",
                    Name = ch.GetProperty("name").GetString() ?? "",
                    Type = ch.GetProperty("type").GetInt32(),
                    Position = ch.TryGetProperty("position", out var pos) ? pos.GetInt32() : 0,
                    ParentId = ch.TryGetProperty("parent_id", out var pid) ? pid.GetString() : null,
                    Topic = ch.TryGetProperty("topic", out var topic) ? topic.GetString() : null,
                    Nsfw = ch.TryGetProperty("nsfw", out var nsfw) && nsfw.GetBoolean(),
                    Bitrate = ch.TryGetProperty("bitrate", out var br) ? br.GetInt32() : 64000,
                    UserLimit = ch.TryGetProperty("user_limit", out var ul) ? ul.GetInt32() : 0,
                    SlowMode = ch.TryGetProperty("rate_limit_per_user", out var sl) ? sl.GetInt32() : 0
                });
            }
            return channels;
        }

        private async Task<DiscordRole?> CreateRole(string guildId, DiscordRole role)
        {
            var body = new
            {
                name = role.Name,
                color = role.Color,
                hoist = role.Hoist,
                permissions = role.Permissions,
                mentionable = role.Mentionable
            };

            var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            var response = await _client.PostAsync($"{BaseUrl}/guilds/{guildId}/roles", content);

            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);
            return new DiscordRole { Id = doc.RootElement.GetProperty("id").GetString() ?? "" };
        }

        private async Task<DiscordChannel?> CreateChannel(string guildId, DiscordChannel channel, string? parentId)
        {
            var bodyDict = new Dictionary<string, object?>
            {
                ["name"] = channel.Name,
                ["type"] = channel.Type,
                ["position"] = channel.Position,
                ["parent_id"] = parentId,
                ["nsfw"] = channel.Nsfw
            };

            if (channel.Type == 0)
            {
                bodyDict["topic"] = channel.Topic;
                bodyDict["rate_limit_per_user"] = channel.SlowMode;
            }
            else if (channel.Type == 2)
            {
                bodyDict["bitrate"] = channel.Bitrate;
                bodyDict["user_limit"] = channel.UserLimit;
            }

            var content = new StringContent(JsonSerializer.Serialize(bodyDict), Encoding.UTF8, "application/json");
            var response = await _client.PostAsync($"{BaseUrl}/guilds/{guildId}/channels", content);

            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);
            return new DiscordChannel { Id = doc.RootElement.GetProperty("id").GetString() ?? "" };
        }

        private async Task DeleteChannel(string channelId)
        {
            await _client.DeleteAsync($"{BaseUrl}/channels/{channelId}");
        }

        private async Task CopyEmojis(string sourceId, string targetId)
        {
            var response = await _client.GetAsync($"{BaseUrl}/guilds/{sourceId}/emojis");
            if (!response.IsSuccessStatusCode) return;

            var json = await response.Content.ReadAsStringAsync();
            var emojis = JsonDocument.Parse(json);
            int count = 0;

            foreach (var emoji in emojis.RootElement.EnumerateArray())
            {
                try
                {
                    var emojiId = emoji.GetProperty("id").GetString();
                    var emojiName = emoji.GetProperty("name").GetString();
                    bool animated = emoji.TryGetProperty("animated", out var anim) && anim.GetBoolean();
                    string ext = animated ? "gif" : "png";
                    string emojiUrl = $"https://cdn.discordapp.com/emojis/{emojiId}.{ext}";

                    var imageBytes = await _client.GetByteArrayAsync(emojiUrl);
                    string base64 = Convert.ToBase64String(imageBytes);
                    string mediaType = animated ? "image/gif" : "image/png";

                    var body = new { name = emojiName, image = $"data:{mediaType};base64,{base64}" };
                    var reqContent = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
                    var res = await _client.PostAsync($"{BaseUrl}/guilds/{targetId}/emojis", reqContent);

                    if (res.IsSuccessStatusCode)
                    {
                        count++;
                        Console.WriteLine($"    ✓ Emoji: {emojiName}");
                    }

                    await Task.Delay(1000);
                }
                catch { }
            }

            Console.WriteLine($"    ✓ Copied {count} emojis");
        }
    }

    public class DiscordRole
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Color { get; set; }
        public bool Hoist { get; set; }
        public string Permissions { get; set; } = "0";
        public bool Mentionable { get; set; }
        public int Position { get; set; }
    }

    public class DiscordChannel
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Type { get; set; }
        public int Position { get; set; }
        public string? ParentId { get; set; }
        public string? Topic { get; set; }
        public bool Nsfw { get; set; }
        public int Bitrate { get; set; } = 64000;
        public int UserLimit { get; set; }
        public int SlowMode { get; set; }
    }
}