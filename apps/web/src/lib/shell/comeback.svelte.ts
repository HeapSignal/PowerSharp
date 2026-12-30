/** Counts how often the connection to the server came back. What could not be loaded without it is loaded again then (FR-AGT-415). */
class Comeback {
  count = $state(0);
}

export const comeback = new Comeback();
