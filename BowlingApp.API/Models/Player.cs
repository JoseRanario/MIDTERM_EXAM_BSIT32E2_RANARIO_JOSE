using System.Collections.Generic;

namespace BowlingApp.API.Models
{
    public class Player
    {
        public int Id { get; set; }
        public string Name { get; set; }

        public int GameId { get; set; }
        public Game Game { get; set; }

        public List<Frame> Frames { get; set; } = new();
    }

}
