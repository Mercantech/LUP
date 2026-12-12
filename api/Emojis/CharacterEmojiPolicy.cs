using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Emojis;

/// <summary>One availability and metadata policy for pickers and the editor assistant.</summary>
public static class CharacterEmojiPolicy
{
    public static IReadOnlyList<CharacterEmojiAsset> Available(IEnumerable<CustomEmoji> existing)
    {
        var rows = existing.ToArray();
        var ids = rows.Select(emoji => emoji.Id).ToHashSet();
        var names = rows.Select(emoji => emoji.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Existing uploads keep their IDs and shortcodes if a legacy row collides.
        return CharacterEmojiCatalog.All.Where(emoji => !ids.Contains(emoji.Id) && !names.Contains(emoji.Name)).ToArray();
    }

    public static EmojiResolvedMetadata Resolve(CharacterEmojiAsset emoji)
    {
        var characterName = emoji.CharacterSlug switch
        {
            "lupp" => "LUPP",
            "beaver" => "bæver",
            "fox" => "ræv",
            "chameleon" => "kamæleonen",
            "whale" => "Docker",
            "gummianden" => "Gummianden",
            "bee" => "Cyberbien",
            "bat" => "Næsebladet",
            "bilbo" => "Bilbo Backend",
            "gitmejsen" => "Gitmejsen",
            "karla" => "Karla Eremitkrebs",
            "iben" => "Iben Ildflue",
            "uptimedaddy" => "UptimeDaddy",
            "knud" => "Knud Kernal",
            _ => "raymond"
        };
        var reaction = emoji.Name[(emoji.CharacterSlug.Length + 1)..];
        var subject = emoji.CharacterSlug switch
        {
            "lupp" => new[] { "Game Design", "spil", "gameplay" },
            "raymond" => new[] { "SQL", "database" },
            "chameleon" => new[] { "Machine Learning", "machinelearning", "maskinlæring", "ML", "kamæleon", "kameleon", "data", "model" },
            "whale" when reaction.StartsWith("aspire_", StringComparison.Ordinal) =>
                new[] { "Aspire", reaction["aspire_".Length..], "hval", "havnekaptajn", "container", "deploy", "deployment" },
            "whale" => new[] { "hval", "havnekaptajn", "DevNet", "Docker", "container", "Compose", "deploy", "deployment" },
            "gummianden" => new[] { "gummiand", "debugging", "fejlfinding", "rubber duck", "VATek" },
            "bee" => new[] { "cyber", "cybersikkerhed", "sikkerhed", "security", "bi" },
            "bat" => new[] { "flagermus", "IoT", "Internet of Things", "sensor", "signal" },
            "bilbo" => new[] { "backend", "API", "EF Core", "C#" },
            "gitmejsen" => new[] { "Git", "versionsstyring", "version control", "topmejse" },
            "karla" => new[] { "Flutter", "Dart", "mobiludvikling", "app", "eremitkrebs" },
            "iben" => new[] { "Blazor", "Razor", "C#", ".NET", "Ildflue" },
            "uptimedaddy" => new[] { "oppetid", "uptime", "drift", "monitorering", "logning", "logging" },
            "knud" when reaction is "natroden" or "night_watch" => new[] { "Linux", "pingvin", "Natroden", "maske", "kappe" },
            "knud" => new[] { "Linux", "terminal", "shell", "pingvin", "opfinder" },
            _ => new[] { "sikkerhed", "test", emoji.CharacterSlug == "beaver" ? "blåt team" : "rødt team" }
        };
        var keywords = EmojiMetadataPolicy.Keywords(new[] { characterName, emoji.CharacterSlug, emoji.Title, "emoji", "reaktion" }
            .Concat(subject).Concat(emoji.Name.Split('_')));
        var category = reaction switch
        {
            "wave" or "hello" or "thumbs_up" or "applause" => "gestures",
            "coffee" or "tea_time" or "good_morning" or "sleepy" or "goodbye" or "humming" => "everyday",
            "break" when emoji.CharacterSlug == "lupp" => "everyday",
            "help" or "listening" or "question" or "idea_notes" or "reading" => "learning",
            "explaining" or "encouragement"
                or "idea" or "sketch" or "game_loop" or "player" or "rules" or "balance" or "random" or "skill"
                or "feedback" or "prototype" or "mini_gdd" or "playtest" or "level" or "checkpoint"
                or "multiplayer" or "accessibility" when emoji.CharacterSlug == "lupp" => "learning",
            "safe_lock" or "check_logs" or "regression_test" or "debugging" or "testing" or "query_ready"
                or "join" or "filter" or "sort" or "primary_key" or "foreign_key" or "normalize" or "transaction"
                or "commit" or "rollback" or "backup" or "restore" or "performance" or "typing" => "technology",
            "controller" or "input" or "bug" or "fix" when emoji.CharacterSlug == "lupp" => "technology",
            "train_model" or "test_data" or "validation" or "overfitting" or "generalization"
                or "features" or "labels" or "classify" or "predict" or "clustering" or "gradient"
                or "loss" or "accuracy" or "precision_recall" or "bias" or "drift" or "retrain"
                or "data_cleaning" or "missing_data" or "explainability" or "privacy" or "tuning" or "baseline" or "processing"
                when emoji.CharacterSlug == "chameleon" => "technology",
            "violin" or "banjo" when emoji.CharacterSlug == "chameleon" => "everyday",
            "dockerfile" or "build_image" or "image_tag" or "registry" or "push" or "pull"
                or "container_run" or "compose" or "environment" or "port_mapping" or "volume"
                or "network" or "health_check" or "logs" or "metrics" or "ci_pipeline"
                or "staging" or "deploy" or "canary" or "rollout" or "outage"
                or "aspire_apphost" or "aspire_klar" or "aspire_spor" or "aspire_udrul"
                when emoji.CharacterSlug == "whale" => "technology",
            "coffee_break" or "tugboat" or "tide_log" when emoji.CharacterSlug == "whale" => "everyday",
            "idea" or "explaining" or "hypothesis" or "pair_debugging"
                when emoji.CharacterSlug == "gummianden" => "learning",
            "reproduce" or "minimal_repro" or "expected_actual" or "isolate" or "first_failure"
                or "breakpoint" or "continue" or "step_over" or "step_into" or "step_out" or "breakpoint_condition"
                or "locals" or "watch" or "call_stack" or "stack_trace" or "logs" or "log_point"
                or "empty_input" or "null_value" or "boundary" or "off_by_one" or "exception" or "timeout"
                or "red_test" or "green_test" or "fix" or "verified"
                when emoji.CharacterSlug == "gummianden" => "technology",
            "idea" when emoji.CharacterSlug == "bee" => "learning",
            "teamwork" when emoji.CharacterSlug == "bee" => "gestures",
            "honeypot" or "decoy_service" or "isolation" or "honeytoken" or "alert" or "observe"
                or "phishing" or "mfa" or "password_manager" or "access_control" or "least_privilege" or "revoke_access"
                or "network_segmentation" or "firewall" or "patch" or "secure_config"
                or "log_review" or "anomaly" or "timeline" or "correlate" or "false_positive" or "scan"
                or "triage" or "containment" or "incident_report" or "escalate" or "all_clear"
                when emoji.CharacterSlug == "bee" => "technology",
            "idea" when emoji.CharacterSlug == "bat" => "learning",
            "approval" or "teamwork" when emoji.CharacterSlug == "bat" => "gestures",
            "spoon" when emoji.CharacterSlug == "bat" => "everyday",
            "recording" or "echo" or "soundcheck" or "noise" or "signal"
                or "sensor" or "distance" or "calibration" or "threshold" or "sampling" or "actuator"
                or "gpio" or "firmware" or "linux" or "serial" or "power" or "restart"
                or "mqtt_publish" or "mqtt_subscribe" or "mqtt_broker" or "topic" or "offline" or "no_reply"
                or "log_review" or "packet_loss" or "battery_low" or "overload" or "fixed"
                when emoji.CharacterSlug == "bat" => "technology",
            "idea" when emoji.CharacterSlug == "bilbo" => "learning",
            "teamwork" when emoji.CharacterSlug == "bilbo" => "gestures",
            "jam" or "jam_tasting" when emoji.CharacterSlug == "bilbo" => "everyday",
            "http_get" or "http_post" or "http_created" or "http_bad_request" or "http_not_found" or "http_server_error"
                or "validation" or "json_payload" or "model_binding" or "auth" or "authorization" or "idempotency"
                or "ef_core" or "dbcontext" or "linq" or "relations" or "migration" or "save_changes"
                or "concurrency" or "conflict" or "unique_constraint" or "log_review" or "unit_test" or "integration_test"
                when emoji.CharacterSlug == "bilbo" => "technology",
            "idea" or "try_again" when emoji.CharacterSlug == "gitmejsen" => "learning",
            "approval" when emoji.CharacterSlug == "gitmejsen" => "gestures",
            "tea" when emoji.CharacterSlug == "gitmejsen" => "everyday",
            "first_commit" or "commit_message" or "branch" or "merge_conflict" or "conflict_resolved" or "release"
                or "stash" or "history" or "branch_switch" or "merge" or "diff" or "review" or "revert" or "tag" or "push" or "pull" or "clean"
                when emoji.CharacterSlug == "gitmejsen" => "technology",
            "success" when emoji.CharacterSlug == "karla" => "gestures",
            "idea" or "prototype" when emoji.CharacterSlug == "karla" => "learning",
            _ when emoji.CharacterSlug == "karla" => "technology",
            "idea" or "focus" when emoji.CharacterSlug == "iben" => "learning",
            "success" or "thanks" or "celebrate" when emoji.CharacterSlug == "iben" => "gestures",
            "thinking" or "surprise" when emoji.CharacterSlug == "iben" => "smileys",
            "break" when emoji.CharacterSlug == "iben" => "everyday",
            _ when emoji.CharacterSlug == "iben" => "technology",
            "idea" when emoji.CharacterSlug == "uptimedaddy" => "learning",
            "thanks" or "celebrate" or "success" when emoji.CharacterSlug == "uptimedaddy" => "gestures",
            "night_shift" or "break" or "royal" when emoji.CharacterSlug == "uptimedaddy" => "everyday",
            "thinking" or "surprise" or "sad" or "angry" or "nervous" or "facepalm" or "laugh"
                when emoji.CharacterSlug == "uptimedaddy" => "smileys",
            _ when emoji.CharacterSlug == "uptimedaddy" => "technology",
            "idea" or "prototype" or "experiment" when emoji.CharacterSlug == "knud" => "learning",
            "thanks" or "celebrate" or "success" when emoji.CharacterSlug == "knud" => "gestures",
            "fish" or "cold" or "music" or "natroden" or "night_watch" when emoji.CharacterSlug == "knud" => "everyday",
            "thinking" or "noot_noot" or "sad" or "angry" or "nervous" or "facepalm" or "laugh"
                when emoji.CharacterSlug == "knud" => "smileys",
            _ when emoji.CharacterSlug == "knud" => "technology",
            _ => "smileys"
        };
        return new(EmojiMetadataPolicy.CleanText(emoji.Alt, EmojiMetadataPolicy.MaxAltText), category, keywords);
    }
}
