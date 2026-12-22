namespace DataContainer.Generated
{
    public class DefinitionBase
    {
        public const int InvalidDefinitionId = -1;
        public int Id { get; set; } = InvalidDefinitionId;
        public string Name { get; set; }
        public bool Invalid()
        {
            return Id == InvalidDefinitionId;
        }
        public virtual void Combine()
        {
        }
        public virtual void LinkDefinitionReferences()
        {
        }
    }
}