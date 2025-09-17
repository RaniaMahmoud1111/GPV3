public class MarkerDTO
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}

public class ItemSimilarityDTO
{
    public int item_id { get; set; }
    public string description { get; set; }
    public string color { get; set; }
    public string subcategory { get; set; }
    public string category { get; set; }
    public string subsubcategory { get; set; }
    public int user_id { get; set; }
    public DateTime? lost_start_datetime { get; set; }
    public DateTime? lost_end_datetime { get; set; }
    public DateTime? found_datetime { get; set; }

    public List<MarkerDTO> markers { get; set; } = new();
}
