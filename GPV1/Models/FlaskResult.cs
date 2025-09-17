namespace GPV1.Models
{
    public class FlaskResult
    {
        public List<SimilarityResult> Results { get; set; }
    }

    public class SimilarityResult
    {
        public int lost_user { get; set; }
        public int lost_item_id { get; set; }
        public int found_user { get; set; }
        public int found_item_id { get; set; }
        public float matching { get; set; }
    }
}
