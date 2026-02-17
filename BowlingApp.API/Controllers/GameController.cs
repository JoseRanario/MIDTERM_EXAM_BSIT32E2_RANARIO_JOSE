using BowlingApp.API.Data;
using BowlingApp.API.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BowlingApp.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class GameController : ControllerBase
    {
        private readonly AppDbContext _context;

        public GameController(AppDbContext context)
        {
            _context = context;
        }

        // POST: api/Game
        [HttpPost]
        public async Task<IActionResult> CreateGame([FromBody] List<string> playerNames)
        {
            var game = new Game { IsFinished = false };

            foreach (var name in playerNames)
            {
                var player = new Player { Name = name };

                for (int i = 1; i <= 10; i++)
                {
                    player.Frames.Add(new Frame
                    {
                        FrameNumber = i
                    });
                }

                game.Players.Add(player);
            }

            _context.Games.Add(game);
            await _context.SaveChangesAsync();

            return Ok(game);
        }

        // GET: api/Game/{id}
        [HttpGet("{id}")]
        public async Task<ActionResult<Game>> GetGame(int id)
        {
            var game = await _context.Games
                .Include(g => g.Players)
                .ThenInclude(p => p.Frames)
                .FirstOrDefaultAsync(g => g.Id == id);

            if (game == null)
                return NotFound();

            return Ok(game);
        }

        // POST: api/Game/{gameId}/roll
        [HttpPost("{gameId}/roll")]
        public async Task<IActionResult> Roll(int gameId, [FromBody] RollRequest request)
        {
            var game = await _context.Games
                .Include(g => g.Players)
                .ThenInclude(p => p.Frames.OrderBy(f => f.FrameNumber))
                .FirstOrDefaultAsync(g => g.Id == gameId);

            if (game == null)
                return NotFound("Game not found.");

            if (game.IsFinished)
                return BadRequest("Game is already finished.");

            var player = game.Players.FirstOrDefault(p => p.Id == request.PlayerId);
            if (player == null)
                return NotFound("Player not found.");

            if (request.Pins < 0 || request.Pins > 10)
                return BadRequest("Pins must be between 0 and 10.");

            var currentFrame = player.Frames
                .OrderBy(f => f.FrameNumber)
                .FirstOrDefault(f => !IsFrameComplete(f));

            if (currentFrame == null)
                return BadRequest("All frames completed for this player.");

            // --- APPLY ROLL ---
            if (currentFrame.Roll1 == null)
            {
                currentFrame.Roll1 = request.Pins;

                // Strike (except 10th frame special handling)
                if (request.Pins == 10 && currentFrame.FrameNumber < 10)
                {
                    currentFrame.Roll2 = 0; // lock frame
                }
            }
            else if (currentFrame.Roll2 == null)
            {
                if (currentFrame.FrameNumber < 10 &&
                    currentFrame.Roll1 + request.Pins > 10)
                    return BadRequest("Total pins in frame cannot exceed 10.");

                currentFrame.Roll2 = request.Pins;
            }
            else if (currentFrame.FrameNumber == 10 && currentFrame.Roll3 == null)
            {
                currentFrame.Roll3 = request.Pins;
            }
            else
            {
                return BadRequest("Frame already complete.");
            }

            // --- RECALCULATE SCORES ---
            CalculateScores(player);

            // --- CHECK IF GAME FINISHED ---
            if (game.Players.All(p => p.Frames.All(f => IsFrameComplete(f))))
            {
                game.IsFinished = true;
            }

            await _context.SaveChangesAsync();

            return Ok(game);
        }

        // =========================
        // HELPER METHODS
        // =========================

        private bool IsFrameComplete(Frame frame)
        {
            if (frame.FrameNumber < 10)
            {
                if (frame.Roll1 == 10)
                    return true;

                return frame.Roll1 != null && frame.Roll2 != null;
            }
            else
            {
                if (frame.Roll1 == null || frame.Roll2 == null)
                    return false;

                if (frame.Roll1 == 10 || frame.Roll1 + frame.Roll2 == 10)
                    return frame.Roll3 != null;

                return true;
            }
        }

        private void CalculateScores(Player player)
        {
            var frames = player.Frames
                .OrderBy(f => f.FrameNumber)
                .ToList();

            int cumulativeScore = 0;

            for (int i = 0; i < frames.Count; i++)
            {
                var frame = frames[i];

                if (!IsFrameComplete(frame))
                {
                    frame.Score = null;
                    continue;
                }

                int frameScore = 0;

                // STRIKE
                if (frame.Roll1 == 10 && frame.FrameNumber < 10)
                {
                    var nextRolls = GetNextRolls(frames, i, 2);
                    if (nextRolls.Count < 2)
                    {
                        frame.Score = null;
                        continue;
                    }

                    frameScore = 10 + nextRolls.Sum();
                }
                // SPARE
                else if (frame.FrameNumber < 10 &&
                         frame.Roll1 + frame.Roll2 == 10)
                {
                    var nextRolls = GetNextRolls(frames, i, 1);
                    if (nextRolls.Count < 1)
                    {
                        frame.Score = null;
                        continue;
                    }

                    frameScore = 10 + nextRolls.First();
                }
                else
                {
                    frameScore = (frame.Roll1 ?? 0) +
                                 (frame.Roll2 ?? 0) +
                                 (frame.Roll3 ?? 0);
                }

                cumulativeScore += frameScore;
                frame.Score = cumulativeScore;
            }
        }

        private List<int> GetNextRolls(List<Frame> frames, int index, int count)
        {
            var rolls = new List<int>();

            for (int i = index + 1; i < frames.Count && rolls.Count < count; i++)
            {
                if (frames[i].Roll1 != null)
                    rolls.Add(frames[i].Roll1.Value);

                if (frames[i].Roll2 != null && rolls.Count < count)
                    rolls.Add(frames[i].Roll2.Value);

                if (frames[i].Roll3 != null && rolls.Count < count)
                    rolls.Add(frames[i].Roll3.Value);
            }

            return rolls;
        }
    }

    public class RollRequest
    {
        public int PlayerId { get; set; }
        public int Pins { get; set; }
    }
}
